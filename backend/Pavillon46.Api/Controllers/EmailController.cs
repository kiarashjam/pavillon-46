using Microsoft.AspNetCore.Mvc;
using Pavillon46.Api.Localization;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

[ApiController]
[Route("api")]
public class EmailController : ControllerBase
{
    // The submission emails the address it is given and the team: kept to what
    // a person, or a household on one connection, could plausibly send.
    private const int SubmitPerEmailMax = 5;
    private const int SubmitPerEmailWindowMs = 60 * 60_000;
    private const int SubmitPerIpMax = 30;
    private const int SubmitPerIpWindowMs = 60 * 60_000;

    private readonly IEmailService _email;
    private readonly ILeadsWebhookService _webhook;
    private readonly IMemberStore _members;
    private readonly IApplicantStore _applicants;
    private readonly IReferralLedger _referrals;
    private readonly IMeetingService _meetings;
    private readonly KeyedRateLimiter _rateLimiter;
    private readonly ILogger<EmailController> _logger;

    public EmailController(
        IEmailService email,
        ILeadsWebhookService webhook,
        IMemberStore members,
        IApplicantStore applicants,
        IReferralLedger referrals,
        IMeetingService meetings,
        KeyedRateLimiter rateLimiter,
        ILogger<EmailController> logger)
    {
        _email = email;
        _webhook = webhook;
        _members = members;
        _applicants = applicants;
        _referrals = referrals;
        _meetings = meetings;
        _rateLimiter = rateLimiter;
        _logger = logger;
    }

    [HttpPost("send-email")]
    public async Task<IActionResult> SendEmail([FromBody] WaitlistSubmitRequest body, CancellationToken ct)
    {
        if (body is null) return BadRequest(new { message = "Invalid request body" });

        var lang = EmailTranslations.NormalizeLang(body.Language);
        var applicantEmail = MeetingRules.OneLine(body.EmailAddress);

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (_rateLimiter.IsRateLimited("waitlist:submit:ip", ip, SubmitPerIpMax, SubmitPerIpWindowMs)
            || (applicantEmail.Length > 0 && _rateLimiter.IsRateLimited("waitlist:submit:email", applicantEmail.ToLowerInvariant(), SubmitPerEmailMax, SubmitPerEmailWindowMs)))
        {
            return StatusCode(429, new { message = "Too many requests. Please try again later.", errorType = "rate_limited" });
        }

        // While the waitlist comes first for meetings, the applicant can choose a
        // time straight away: their link goes in the confirmation email and back
        // to the thank-you page. The page submits only after the SMS check (this
        // endpoint has never re-checked it), and a link books only for the
        // address it names, the one the confirmation goes to.
        (string Token, string Url)? bookingLink = null;
        if (MeetingRules.IsEmail(applicantEmail))
        {
            try
            {
                bookingLink = await _meetings.WaitlistBookingLinkAsync(applicantEmail, body.FirstName ?? "", body.LastName ?? "", lang, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("waitlist.booking_link_failed error={Error}", ex.GetType().Name);
            }
        }

        try
        {
            await _email.SendWaitlistEmailsAsync(body, lang, bookingLink?.Url, ct);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("missing", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError(ex, "Email send failed due to missing config");
            return StatusCode(500, new
            {
                message = "Server configuration error",
                detail = ex.Message,
                email = new { ok = false, provider = "sendgrid", summary = "Configuration is missing for SendGrid." },
                webhook = new { ok = false, attempted = false, skipped = true, reason = "emails_not_sent", summary = "Webhook is only run after both emails send successfully." }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Email send failed");
            return StatusCode(500, new
            {
                message = "Error sending emails",
                email = new { ok = false, provider = "sendgrid", stage = "sendgrid_send", summary = "SendGrid did not accept one or both messages. No lead webhook was called because emails did not complete." },
                webhook = new { ok = false, attempted = false, skipped = true, reason = "emails_not_sent", summary = "Webhook is only run after both emails send successfully." }
            });
        }

        var fullName = $"{body.FirstName} {body.LastName}".Trim();
        var fullPhone = $"{body.CountryCode ?? "+33"} {body.PhoneNumber}".Trim();

        // If a referral code was supplied (typed, or pre-filled from a member's
        // share link), resolve it to the referring member so Cadence sees who
        // referred this signup — same semantics as a dashboard referral.
        var source = "website-form";
        string? referredBy = null;
        string? referrerEmail = null;
        string? referrerCode = null;
        var referralCode = body.ReferralCode?.Trim();
        if (!string.IsNullOrEmpty(referralCode))
        {
            var referrer = await _members.GetByReferralCodeAsync(referralCode, ct);
            if (referrer is not null)
            {
                referredBy = $"{referrer.FirstName} {referrer.LastName}".Trim();
                referrerEmail = referrer.Email;
                referrerCode = referrer.ReferralCode;
                source = "Referral from pavillon46.ch";
                // The member's referral, here too: in their portal and the admin's referrals, counted.
                try
                {
                    await _referrals.RecordPendingAsync(referrer, body.FirstName ?? "", body.LastName ?? "", body.EmailAddress ?? "", fullPhone, body.Language ?? "fr", ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "The referral from the public form could not be recorded");
                }
            }
        }

        // On the waitlist here too, so "Already on the waitlist? Get your booking
        // link" finds them, and the team sees them under Submitters. A referral
        // recorded just above is that record already.
        await RecordApplicantAsync(body, applicantEmail, fullPhone, lang, ct);

        var lead = new LeadPayload(
            Name: fullName,
            Email: (body.EmailAddress ?? "").Trim(),
            Phone: fullPhone,
            CompanyName: "",
            Source: source,
            ReferredBy: referredBy,
            ReferrerEmail: referrerEmail,
            ReferralCode: referrerCode,
            Language: lang);

        var webhookResult = await _webhook.PostLeadAsync(lead, ct);

        return Ok(new
        {
            message = "Emails sent successfully",
            // Only while the waitlist comes first: the thank-you page offers to
            // choose a time with it. The link is this person's alone.
            booking = bookingLink is { } link ? new { link = link.Token } : null,
            email = new
            {
                ok = true,
                provider = "sendgrid",
                summary = "Admin notification and user confirmation were both accepted by SendGrid.",
                sends = new object[]
                {
                    new { role = "admin_notification", ok = true, description = "Waitlist signup notification to the configured admin inbox." },
                    new { role = "user_confirmation", ok = true, description = "Confirmation email to the address submitted on the form.", sentTo = body.EmailAddress }
                }
            },
            webhook = webhookResult.Skipped
                ? (object)new
                {
                    ok = false,
                    attempted = false,
                    skipped = true,
                    reason = webhookResult.Reason,
                    summary = webhookResult.Summary
                }
                : new
                {
                    ok = webhookResult.Ok,
                    attempted = true,
                    skipped = false,
                    httpStatus = webhookResult.HttpStatus,
                    destinationHost = webhookResult.DestinationHost,
                    summary = webhookResult.Summary,
                    error = webhookResult.Ok ? null : webhookResult.Error
                }
        });
    }

    /// <summary>
    /// Adds the submitter to the Applicants store unless that address is there
    /// already (a referral, an earlier submission, someone the team added).
    /// Never fails the submission: the emails have gone.
    /// </summary>
    private async Task RecordApplicantAsync(WaitlistSubmitRequest body, string email, string phone, string lang, CancellationToken ct)
    {
        if (!MeetingRules.IsEmail(email)) return;
        try
        {
            if ((await _applicants.ListByEmailAsync(email, ct)).Count > 0) return;
            static string Name(string? value)
            {
                var name = MeetingRules.OneLine(value);
                return name.Length > MeetingRules.MaxNameLength ? name[..MeetingRules.MaxNameLength].Trim() : name;
            }
            var now = DateTime.UtcNow.ToString("o");
            var applicant = new Applicant
            {
                Id = Guid.NewGuid().ToString("N"),
                FirstName = Name(body.FirstName),
                LastName = Name(body.LastName),
                Email = email,
                Phone = MeetingRules.OneLine(phone),
                Message = "Joined the waitlist on pavillon46.ch.",
                ApplicationCode = PasswordHasher.GenerateApplicationCode(),
                Status = "pending",
                PreferredLanguage = lang,
                CreatedAt = now,
                UpdatedAt = now,
            };
            await _applicants.AddAsync(applicant, ct);
            _logger.LogInformation("waitlist.applicant_recorded applicant={ApplicantId}", applicant.Id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("waitlist.applicant_record_failed error={Error}", ex.GetType().Name);
        }
    }
}
