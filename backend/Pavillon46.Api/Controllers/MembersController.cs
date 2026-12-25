using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

[ApiController]
[Route("api/members")]
[MemberAuthorize]
public class MembersController : ControllerBase
{
    private readonly IMemberStore _members;
    private readonly IApplicantStore _applicants;
    private readonly IAnnouncementService _announcements;
    private readonly INewsletterStore _newsletters;
    private readonly ILeadsWebhookService _webhook;
    private readonly IEmailService _email;
    private readonly IPasswordResetTokenStore _resetTokens;
    private readonly ITokenService _tokens;
    private readonly IReferralLedger _referrals;
    private readonly KeyedRateLimiter _rateLimiter;
    private readonly SiteOptions _site;
    private readonly ILogger<MembersController> _logger;

    // A member refers a handful of people, not dozens. This caps what the referral form can do in
    // their name (a first referral emails the person); it says nothing about anyone referred.
    private const int ReferralsPerMemberMax = 10;
    private const int ReferralsPerMemberWindowMs = 24 * 60 * 60_000;

    public MembersController(
        IMemberStore members,
        IApplicantStore applicants,
        IAnnouncementService announcements,
        INewsletterStore newsletters,
        ILeadsWebhookService webhook,
        IEmailService email,
        IPasswordResetTokenStore resetTokens,
        ITokenService tokens,
        IReferralLedger referrals,
        KeyedRateLimiter rateLimiter,
        IOptions<SiteOptions> site,
        ILogger<MembersController> logger)
    {
        _members = members;
        _applicants = applicants;
        _announcements = announcements;
        _newsletters = newsletters;
        _webhook = webhook;
        _email = email;
        _resetTokens = resetTokens;
        _tokens = tokens;
        _referrals = referrals;
        _rateLimiter = rateLimiter;
        _site = site.Value;
        _logger = logger;
    }

    private async Task<Member?> CurrentMemberAsync(CancellationToken ct)
    {
        var principal = HttpContext.GetMember();
        if (principal is null) return null;
        return await _members.GetByIdAsync(principal.MemberId, ct);
    }

    private string ShareUrl(string referralCode) =>
        $"{_site.Url.TrimEnd('/')}/waitlist?ref={Uri.EscapeDataString(referralCode)}";

    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });
        return Ok(MemberDto.From(member));
    }

    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe([FromBody] UpdateProfileRequest body, CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });

        // On the account as it is now: the team can correct it at the same moment.
        var saved = await _members.UpdateAsync(member.Id, now =>
        {
            if (body.FirstName is not null) now.FirstName = MeetingRules.OneLine(body.FirstName, MeetingRules.MaxNameLength);
            if (body.LastName is not null) now.LastName = MeetingRules.OneLine(body.LastName, MeetingRules.MaxNameLength);
            if (body.Phone is not null) now.Phone = MeetingRules.OneLine(body.Phone, MeetingRules.MaxPhoneTextLength);
            if (body.City is not null) now.City = MeetingRules.OneLine(body.City, MeetingRules.MaxCityLength);
            if (body.Country is not null) now.Country = MeetingRules.OneLine(body.Country, MeetingRules.MaxCityLength);
            if (body.PreferredLanguage is not null) now.PreferredLanguage = body.PreferredLanguage.Trim().ToLowerInvariant() == "en" ? "en" : "fr";
            now.UpdatedAt = DateTime.UtcNow.ToString("o");
            return true;
        }, ct);
        return saved is null ? Unauthorized(new { message = "Member not found." }) : Ok(MemberDto.From(saved));
    }

    [HttpPost("me/change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest body, CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });

        var newPassword = body.NewPassword ?? "";
        if (newPassword.Length < 8)
        {
            return BadRequest(new { message = "Your new password must be at least 8 characters." });
        }

        // If the member is not in the forced-reset state, require the current
        // password to authorize the change.
        if (!member.MustChangePassword)
        {
            if (string.IsNullOrEmpty(body.CurrentPassword) || !PasswordHasher.Verify(body.CurrentPassword, member.PasswordHash))
            {
                return BadRequest(new { message = "Your current password is incorrect." });
            }
        }

        member.PasswordHash = PasswordHasher.Hash(newPassword);
        member.MustChangePassword = false;
        // Invalidate every session issued before this change.
        member.PasswordVersion = unchecked(member.PasswordVersion + 1);
        member.UpdatedAt = DateTime.UtcNow.ToString("o");
        await _members.UpsertAsync(member, ct);

        // Any password change invalidates all outstanding reset tokens for
        // this member — a leaked email link can no longer take over the
        // account after the owner has knowingly rotated their password.
        try
        {
            await _resetTokens.InvalidateAllForMemberAsync(member.Id, "password_changed", ct, "member");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to invalidate reset tokens for {MemberId} after password change", member.Id);
        }

        // Best-effort confirmation email; never fail the change if email is down.
        try
        {
            await _email.SendPasswordChangedAsync(member, member.PreferredLanguage, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Password-changed confirmation email failed for {Email}", member.Email);
        }

        // Re-issue the session token so it carries the bumped PasswordVersion.
        // Without this the caller's existing token has a stale `pv` and is
        // rejected by MemberAuthorizeFilter on the very next request — which
        // logged every invited member straight back out to /login the moment
        // they set their first password. Mirrors AdminAuthController.
        var (newToken, expiresAt) = _tokens.Create(member);
        return Ok(new LoginResponse
        {
            Token = newToken,
            ExpiresAt = expiresAt.UtcDateTime.ToString("o"),
            Member = MemberDto.From(member),
        });
    }

    [HttpGet("me/referrals")]
    public async Task<IActionResult> MyReferrals(CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });

        var applicants = await _applicants.ListByReferrerAsync(member.Id, ct);
        return Ok(new MemberReferralsResponse
        {
            // As the member referred them, newest first (see ApplicantDto.ForReferrer).
            Applicants = applicants.Select(ApplicantDto.ForReferrer).OrderByDescending(a => a.CreatedAt, StringComparer.Ordinal).ToList(),
            ReferralCode = member.ReferralCode,
            ShareUrl = ShareUrl(member.ReferralCode),
            Total = applicants.Count,
            Pending = applicants.Count(a => a.Status is "pending" or "reviewing"),
            Accepted = applicants.Count(a => a.Status == "accepted"),
            BonusPoints = member.BonusPoints,
        });
    }

    /// <summary>
    /// Refer someone. Every valid referral is answered the same way, whoever the person is:
    /// already a member, on the waitlist, or referred by another member, the member sees it
    /// recorded and pending (security rule 1). The club's team decides in CadenceE who is
    /// credited (ReferralLedger). Only a member referring the same address twice is told so,
    /// which reveals nothing they did not know.
    /// </summary>
    [HttpPost("me/referrals")]
    public async Task<IActionResult> CreateReferral([FromBody] ReferralRequest body, CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });

        var firstName = MeetingRules.OneLine(body.FirstName, MeetingRules.MaxNameLength);
        var lastName = MeetingRules.OneLine(body.LastName, MeetingRules.MaxNameLength);
        var email = MeetingRules.OneLine(body.Email);
        var phone = MeetingRules.OneLine(body.Phone, MeetingRules.MaxPhoneTextLength);
        var city = MeetingRules.OneLine(body.City, MeetingRules.MaxCityLength);
        var message = Clip(MeetingRules.Paragraphs(body.Message), MeetingRules.MaxMessageLength);
        var language = string.Equals(body.Language?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "fr";

        if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName))
        {
            return BadRequest(new { message = "First and last name are required." });
        }
        if (string.IsNullOrEmpty(email) && string.IsNullOrEmpty(phone))
        {
            return BadRequest(new { message = "Provide at least an email or a phone number." });
        }
        if (email.Length > 0 && !MeetingRules.IsEmail(email))
        {
            return BadRequest(new { message = "That email address does not look right.", errorType = "invalid_email" });
        }

        if (_rateLimiter.IsRateLimited("referral:member", member.Id, ReferralsPerMemberMax, ReferralsPerMemberWindowMs))
        {
            return StatusCode(429, new { message = "You have sent many referrals today. Please try again tomorrow.", errorType = "referral_rate_limited" });
        }

        var result = await _referrals.RecordFromPortalAsync(member, new PortalReferral(firstName, lastName, email, phone, city, message, language), ct);
        if (result.AlreadyReferredByYou || result.Applicant is null)
        {
            return Conflict(new { message = "You have already referred this person.", errorType = "already_referred" });
        }
        var applicant = result.Applicant;
        var referrerName = $"{member.FirstName} {member.LastName}".Trim();

        // Only the first time anyone refers this address, and never to a member: the person is
        // told who referred them, once. A waitlist applicant is greeted as they signed up.
        if (result.FirstReferral && email.Length > 0)
        {
            QueueReferralNotice(applicant.Id, applicant.Email, applicant.FirstName, referrerName, result.Language);
        }

        // Push the referred person to the CRM (Cadence) as a lead, tagged with the source and who
        // referred them, every time: for someone CadenceE has already, it records this member as a
        // further referrer for the team to decide. Best-effort: a webhook failure must not fail
        // the member's referral submission.
        try
        {
            await _webhook.PostLeadAsync(LeadPayload.Referred($"{firstName} {lastName}".Trim(), email, phone, member, result.Language), ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Referral lead webhook failed for applicant {Id}", applicant.Id);
        }

        return Ok(new ReferralResponse
        {
            Applicant = ApplicantDto.ForReferrer(applicant),
            ReferralCode = member.ReferralCode,
            ApplicationCode = applicant.ApplicationCode,
            ShareUrl = ShareUrl(member.ReferralCode),
        });
    }

    /// <summary>
    /// Sends the referral notice in the background. The member's answer must take as long whether
    /// or not the person is emailed, or its timing would tell them the person was known already.
    /// A failure is logged by the applicant's record id, never the address, and fails nothing.
    /// </summary>
    private void QueueReferralNotice(string applicantId, string email, string firstName, string referrerName, string lang)
    {
        if (!_email.IsConfigured)
        {
            _logger.LogWarning("referral.notice_skipped applicant={ApplicantId} reason=sendgrid_not_configured", applicantId);
            return;
        }
        var mailer = _email;
        var logger = _logger;
        _ = Task.Run(async () =>
        {
            try
            {
                await mailer.SendReferralNoticeAsync(email, firstName, referrerName, lang, CancellationToken.None);
                logger.LogInformation("referral.notice_sent applicant={ApplicantId} lang={Lang}", applicantId, lang);
            }
            catch (Exception ex)
            {
                logger.LogWarning("referral.notice_failed applicant={ApplicantId} error={Error}", applicantId, ex.GetType().Name);
            }
        });
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max].Trim();

    [HttpGet("events")]
    public async Task<IActionResult> Events([FromQuery] string? lang, CancellationToken ct)
    {
        var resolved = string.IsNullOrEmpty(lang) ? "fr" : lang;
        var announcements = await _announcements.GetForLanguageAsync(resolved, ct);
        return Ok(new { announcements });
    }

    /// <summary>
    /// Member-facing feed of published (and sent) newsletters. Sorted by
    /// PublishedAt descending; title/body pre-localized based on the
    /// <c>lang</c> query param (defaults to FR when missing).
    /// </summary>
    [HttpGet("newsletters")]
    public async Task<IActionResult> ListNewsletters([FromQuery] string? lang, CancellationToken ct)
    {
        var isEn = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
        var all = await _newsletters.ListAsync(ct);

        var newsletters = all
            .Where(n =>
                string.Equals(n.Status, "published", StringComparison.OrdinalIgnoreCase)
                || string.Equals(n.Status, "sent", StringComparison.OrdinalIgnoreCase))
            .Where(n => !string.IsNullOrWhiteSpace(n.PublishedAt))
            .OrderByDescending(n => n.PublishedAt, StringComparer.Ordinal)
            .Select(n => new MemberNewsletterDto
            {
                Id = n.Id,
                Date = (n.PublishedAt ?? "").Length >= 10 ? (n.PublishedAt ?? "")[..10] : (n.PublishedAt ?? ""),
                Tag = n.Tag,
                Title = isEn ? (string.IsNullOrWhiteSpace(n.TitleEn) ? n.TitleFr : n.TitleEn) : n.TitleFr,
                Body = isEn ? (string.IsNullOrWhiteSpace(n.BodyEn) ? n.BodyFr : n.BodyEn) : n.BodyFr,
                CoverImageUrl = n.CoverImageUrl,
            })
            .ToList();

        return Ok(new { newsletters });
    }

    [HttpPost("newsletters/opt-out")]
    public async Task<IActionResult> OptOutNewsletters(CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });

        if (!member.NewsletterOptOut)
        {
            member.NewsletterOptOut = true;
            member.UpdatedAt = DateTime.UtcNow.ToString("o");
            await _members.UpsertAsync(member, ct);
        }
        return NoContent();
    }

    [HttpPost("newsletters/opt-in")]
    public async Task<IActionResult> OptInNewsletters(CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });

        if (member.NewsletterOptOut)
        {
            member.NewsletterOptOut = false;
            member.UpdatedAt = DateTime.UtcNow.ToString("o");
            await _members.UpsertAsync(member, ct);
        }
        return NoContent();
    }
}
