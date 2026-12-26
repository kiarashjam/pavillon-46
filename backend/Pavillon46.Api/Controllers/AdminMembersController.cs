using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Assistant;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

[ApiController]
[Route("api/admin")]
[AdminAuthorize]
public class AdminMembersController : ControllerBase
{
    private readonly IMemberStore _members;
    private readonly IApplicantStore _applicants;
    private readonly IEmailService _email;
    private readonly IPasswordResetTokenStore _resetTokens;
    private readonly IReferralLedger _referrals;
    private readonly ILeadsWebhookService _webhook;
    private readonly AuthOptions _auth;
    private readonly ILogger<AdminMembersController> _logger;

    public AdminMembersController(
        IMemberStore members,
        IApplicantStore applicants,
        IEmailService email,
        IPasswordResetTokenStore resetTokens,
        IReferralLedger referrals,
        ILeadsWebhookService webhook,
        IOptions<AuthOptions> auth,
        ILogger<AdminMembersController> logger)
    {
        _members = members;
        _applicants = applicants;
        _email = email;
        _resetTokens = resetTokens;
        _referrals = referrals;
        _webhook = webhook;
        _auth = auth.Value;
        _logger = logger;
    }

    private static string NormalizeLang(string? lang) =>
        string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "fr";

    [HttpGet("members")]
    public async Task<IActionResult> ListMembers(CancellationToken ct)
    {        var members = await _members.ListAsync(ct);
        var dtos = members
            .OrderByDescending(m => m.CreatedAt, StringComparer.Ordinal)
            .Select(MemberDto.From)
            .ToList();
        return Ok(new { members = dtos, total = dtos.Count });
    }

    [HttpPost("members")]
    public async Task<IActionResult> CreateMember([FromBody] CreateMemberRequest body, CancellationToken ct)
    {
        var email = body.Email?.Trim() ?? "";
        var firstName = body.FirstName?.Trim() ?? "";
        var lastName = body.LastName?.Trim() ?? "";

        if (string.IsNullOrEmpty(email) || !email.Contains('@'))
        {
            return BadRequest(new { message = "A valid email is required." });
        }
        if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName))
        {
            return BadRequest(new { message = "First and last name are required." });
        }

        var existing = await _members.GetByEmailAsync(email, ct);
        if (existing is not null)
        {
            return Conflict(new { message = "A member with this email already exists." });
        }

        var password = PasswordHasher.GeneratePassword();
        var referralCode = await GenerateUniqueReferralCodeAsync(ct);
        var now = DateTime.UtcNow.ToString("o");

        var member = new Member
        {
            Id = Guid.NewGuid().ToString("N"),
            Email = email,
            PasswordHash = PasswordHasher.Hash(password),
            Title = body.Title?.Trim() ?? "",
            FirstName = firstName,
            LastName = lastName,
            Phone = body.Phone?.Trim() ?? "",
            City = body.City?.Trim() ?? "",
            Country = body.Country?.Trim() ?? "",
            ContractRef = body.ContractRef?.Trim() ?? "",
            Notes = body.Notes?.Trim() ?? "",
            Role = "member",
            Status = "active",
            ReferralCode = referralCode,
            PreferredLanguage = NormalizeLang(body.Language),
            // Temporary password set by admin → force a reset on first login.
            MustChangePassword = true,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await _members.UpsertAsync(member, ct);

        var emailSent = false;
        string? emailError = null;
        if (body.SendEmail)
        {
            try
            {
                await _email.SendMemberCredentialsAsync(member, password, member.PreferredLanguage, ct);
                emailSent = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send credentials email to {Email}", email);
                emailError = ex.Message;
            }
        }

        return Ok(new CreateMemberResponse
        {
            Member = MemberDto.From(member),
            Password = password,
            EmailSent = emailSent,
            EmailError = emailError,
        });
    }

    [HttpPost("members/send-credentials")]
    public async Task<IActionResult> SendCredentials([FromBody] SendCredentialsRequest body, CancellationToken ct)
    {
        Member? member = null;
        if (!string.IsNullOrWhiteSpace(body.MemberId))
            member = await _members.GetByIdAsync(body.MemberId!.Trim(), ct);
        else if (!string.IsNullOrWhiteSpace(body.Email))
            member = await _members.GetByEmailAsync(body.Email!.Trim(), ct);

        if (member is null) return NotFound(new { message = "Member not found." });
        if (string.IsNullOrWhiteSpace(body.Password))
            return BadRequest(new { message = "Password is required to send credentials." });

        try
        {
            await _email.SendMemberCredentialsAsync(member, body.Password!, member.PreferredLanguage, ct);
            return Ok(new { ok = true, emailSent = true, sentTo = member.Email });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send credentials email to {Email}", member.Email);
            return StatusCode(500, new { ok = false, emailSent = false, message = ex.Message });
        }
    }

    [HttpPost("members/{id}/reset-password")]
    public async Task<IActionResult> ResetPassword(string id, [FromQuery] bool sendEmail, CancellationToken ct)
    {
        var member = await _members.GetByIdAsync(id, ct);
        if (member is null) return NotFound(new { message = "Member not found." });

        var password = PasswordHasher.GeneratePassword();
        member.PasswordHash = PasswordHasher.Hash(password);
        member.MustChangePassword = true;
        // Force every existing session for this member to log out.
        member.PasswordVersion = unchecked(member.PasswordVersion + 1);
        member.UpdatedAt = DateTime.UtcNow.ToString("o");
        await _members.UpsertAsync(member, ct);

        // Admin resets invalidate any outstanding self-serve reset tokens so
        // the freshly-issued admin credentials are the only path back in.
        try
        {
            await _resetTokens.InvalidateAllForMemberAsync(member.Id, "password_changed", ct, "member");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to invalidate reset tokens for {MemberId} after admin reset", member.Id);
        }

        var emailSent = false;
        string? emailError = null;
        if (sendEmail)
        {
            try
            {
                await _email.SendMemberCredentialsAsync(member, password, member.PreferredLanguage, ct);
                emailSent = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send reset credentials email to {Email}", member.Email);
                emailError = ex.Message;
            }
        }

        return Ok(new CreateMemberResponse
        {
            Member = MemberDto.From(member),
            Password = password,
            EmailSent = emailSent,
            EmailError = emailError,
        });
    }

    [HttpPut("members/{id}")]
    public async Task<IActionResult> UpdateMember(string id, [FromBody] UpdateMemberRequest body, CancellationToken ct)
    {
        var member = await _members.GetByIdAsync(id, ct);
        if (member is null) return NotFound(new { message = "Member not found." });

        // Email can be changed, but must stay a valid, unique address.
        if (body.Email is not null)
        {
            var newEmail = body.Email.Trim();
            if (string.IsNullOrEmpty(newEmail) || !newEmail.Contains('@'))
                return BadRequest(new { message = "A valid email is required." });
            if (!string.Equals(newEmail, member.Email, StringComparison.OrdinalIgnoreCase))
            {
                var clash = await _members.GetByEmailAsync(newEmail, ct);
                if (clash is not null && !string.Equals(clash.Id, member.Id, StringComparison.Ordinal))
                    return Conflict(new { message = "Another member already uses this email." });
                member.Email = newEmail;
            }
        }

        if (body.Title is not null) member.Title = body.Title.Trim();
        if (body.FirstName is not null) member.FirstName = body.FirstName.Trim();
        if (body.LastName is not null) member.LastName = body.LastName.Trim();
        if (body.Phone is not null) member.Phone = body.Phone.Trim();
        if (body.City is not null) member.City = body.City.Trim();
        if (body.Country is not null) member.Country = body.Country.Trim();
        if (body.ContractRef is not null) member.ContractRef = body.ContractRef.Trim();
        if (body.Notes is not null) member.Notes = body.Notes.Trim();
        if (body.Language is not null) member.PreferredLanguage = NormalizeLang(body.Language);
        if (body.Status is not null)
        {
            var status = body.Status.Trim().ToLowerInvariant();
            if (status is not ("active" or "inactive" or "suspended"))
                return BadRequest(new { message = "Status must be one of: active, inactive, suspended." });
            member.Status = status;
        }
        // The membership start: a date, or "to be confirmed". Either replaces the other.
        if (body.MembershipStartDate is not null)
        {
            var start = body.MembershipStartDate.Trim();
            if (start.Length > 0
                && (!DateTime.TryParseExact(start, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var date)
                    || date.Year is < 2000 or > 2100))
                return BadRequest(new { message = "The start date must be a date (yyyy-MM-dd)." });
            member.MembershipStartDate = start;
            if (start.Length > 0) member.MembershipStartUndetermined = false;
        }
        if (body.MembershipStartUndetermined is bool undetermined && string.IsNullOrEmpty(body.MembershipStartDate?.Trim()))
        {
            member.MembershipStartUndetermined = undetermined;
            if (undetermined) member.MembershipStartDate = "";
        }

        member.UpdatedAt = DateTime.UtcNow.ToString("o");
        await _members.UpsertAsync(member, ct);
        return Ok(MemberDto.From(member));
    }

    /// <summary>
    /// Corrects how a member is reached and when the membership starts, and only while the account
    /// is still as the caller read it. Answers what was there before. Nobody is told, and the CRM
    /// keeps what it has.
    /// </summary>
    [HttpPatch("members/{id}/contact")]
    [AnswersRefusals]
    public async Task<object> ChangeMemberContact(string id, [FromBody] ChangeMemberContactRequest body, CancellationToken ct)
    {
        (Contact? before, Contact? after) = (null, null);
        var known = await _members.GetByIdAsync(id, ct);
        var member = known is null ? null : await _members.UpdateAsync(known.Id, row =>
        {
            before = Contact.Of(row);
            after = before.With(body, row.UpdatedAt);
            after?.Put(row);
            return after is not null;
        }, ct);
        if (member is null) throw new Refusal("not_found", "There is no such member.", StatusCodes.Status404NotFound);
        return new { id = member.Id, name = $"{member.FirstName} {member.LastName}".Trim(), changed = after is not null, version = member.UpdatedAt, before };
    }

    [HttpDelete("members/{id}")]
    public async Task<IActionResult> DeleteMember(string id, CancellationToken ct)
    {
        var member = await _members.GetByIdAsync(id, ct);
        if (member is null) return NotFound(new { message = "Member not found." });

        await _members.DeleteAsync(member.Id, ct);
        _logger.LogInformation("Admin deleted member {Id} ({Email})", member.Id, member.Email);
        return Ok(new { ok = true, id = member.Id });
    }

    [HttpGet("applicants")]
    public async Task<IActionResult> ListApplicants(CancellationToken ct)
    {        var applicants = await _applicants.ListAsync(ct);
        var dtos = applicants.Select(ApplicantDto.From).ToList();
        return Ok(new
        {
            applicants = dtos,
            total = dtos.Count,
            pending = dtos.Count(a => a.Status is "pending" or "reviewing"),
            accepted = dtos.Count(a => a.Status == "accepted"),
            declined = dtos.Count(a => a.Status == "declined"),
        });
    }

    [HttpPost("applicants")]
    public async Task<IActionResult> CreateApplicant([FromBody] CreateApplicantRequest? body, CancellationToken ct)
    {
        var firstName = body?.FirstName?.Trim() ?? "";
        var lastName = body?.LastName?.Trim() ?? "";
        var email = body?.Email?.Trim() ?? "";
        var phone = body?.Phone?.Trim() ?? "";

        if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName))
            return BadRequest(new { message = "First and last name are required." });
        if (string.IsNullOrEmpty(email) && string.IsNullOrEmpty(phone))
            return BadRequest(new { message = "Provide at least an email or a phone number." });

        var status = (body?.Status ?? "pending").Trim().ToLowerInvariant();
        if (status is not ("pending" or "reviewing" or "accepted" or "declined"))
            return BadRequest(new { message = "Status must be one of: pending, reviewing, accepted, declined." });

        using var turn = await _referrals.TurnAsync(ct);
        var referrer = await ResolveReferrerAsync(body?.ReferrerMemberId, body?.ReferralCode, ct);
        if (!string.IsNullOrWhiteSpace(body?.ReferrerMemberId) || !string.IsNullOrWhiteSpace(body?.ReferralCode))
        {
            if (referrer is null)
                return BadRequest(new { message = "That referrer could not be found." });
        }

        var now = DateTime.UtcNow;
        var applicant = new Applicant
        {
            Id = Guid.NewGuid().ToString("N"),
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            Phone = phone,
            City = body?.City?.Trim() ?? "",
            Message = body?.Message?.Trim() ?? "",
            ReferralCode = referrer?.ReferralCode ?? "",
            ApplicationCode = PasswordHasher.GenerateApplicationCode(),
            ReferrerMemberId = referrer?.Id ?? "",
            ReferrerName = referrer is null ? "" : $"{referrer.FirstName} {referrer.LastName}".Trim(),
            ReferrerEmail = referrer?.Email ?? "",
            Status = status,
            PreferredLanguage = NormalizeLang(body?.Language),
            CreatedAt = now.ToString("o"),
            UpdatedAt = now.ToString("o"),
        };

        if (referrer is not null)
        {
            referrer.ReferralCount += 1;
            referrer.UpdatedAt = now.ToString("o");
            await AwardIfAcceptedAsync(applicant, referrer, becomingAccepted: status == "accepted", ct);
            await _members.UpsertAsync(referrer, ct);
        }

        await _applicants.AddAsync(applicant, ct);
        return Ok(ApplicantDto.From(applicant));
    }

    [HttpPatch("applicants/{id}")]
    public async Task<IActionResult> UpdateApplicant(string id, [FromBody] UpdateApplicantRequest? body, CancellationToken ct)
    {
        using var turn = await _referrals.TurnAsync(ct);
        var applicant = await _applicants.GetByIdAsync(id, ct);
        if (applicant is null) return NotFound(new { message = "Applicant not found." });

        if (body?.FirstName is not null) applicant.FirstName = body.FirstName.Trim();
        if (body?.LastName is not null) applicant.LastName = body.LastName.Trim();
        if (body?.Email is not null) applicant.Email = body.Email.Trim();
        if (body?.Phone is not null) applicant.Phone = body.Phone.Trim();
        if (body?.City is not null) applicant.City = body.City.Trim();
        if (body?.Message is not null) applicant.Message = body.Message.Trim();

        if (body?.ReferrerMemberId is not null || body?.ReferralCode is not null)
        {
            var referrer = await ResolveReferrerAsync(body.ReferrerMemberId, body.ReferralCode, ct);
            if (referrer is null && (!string.IsNullOrWhiteSpace(body.ReferrerMemberId) || !string.IsNullOrWhiteSpace(body.ReferralCode)))
                return BadRequest(new { message = "That referrer could not be found." });
            // What the previous referrer typed is theirs; another referrer sees the row itself.
            if (!string.Equals(applicant.ReferrerMemberId, referrer?.Id ?? "", StringComparison.Ordinal)) applicant.AsReferred = null;
            applicant.ReferrerMemberId = referrer?.Id ?? "";
            applicant.ReferrerName = referrer is null ? "" : $"{referrer.FirstName} {referrer.LastName}".Trim();
            applicant.ReferrerEmail = referrer?.Email ?? "";
            applicant.ReferralCode = referrer?.ReferralCode ?? "";
        }

        var status = body?.Status?.Trim().ToLowerInvariant();
        if (status is not (null or "pending" or "reviewing" or "accepted" or "declined"))
            return BadRequest(new { message = "Status must be one of: pending, reviewing, accepted, declined." });

        await _referrals.AnswerAsync(applicant, status ?? applicant.Status, HttpContext.GetAdmin()!.MemberId, ct);
        return Ok(ApplicantDto.From(applicant));
    }

    /// <summary>
    /// Answers one entry of the waitlist and changes nothing else of it, and only while it has the
    /// status that the caller saw. Nobody gets an email, no account is made and the CRM is not told.
    /// </summary>
    [HttpPut("applicants/{id}/status")]
    public async Task<IActionResult> AnswerApplicant(string id, [FromBody] AnswerApplicantRequest body, CancellationToken ct)
    {
        static string? Known(string? said) => said?.Trim().ToLowerInvariant() is ("pending" or "reviewing" or "accepted" or "declined") and { } status ? status : null;
        if (Known(body.Status) is not { } status || Known(body.Expected) is not { } expected)
            return BadRequest(new { message = "Status and expected must each be one of: pending, reviewing, accepted, declined.", errorType = "unknown_choice" });

        using var turn = await _referrals.TurnAsync(ct);
        var applicant = await _applicants.GetByIdAsync(id, ct);
        if (applicant is null) return NotFound(new { message = "There is no such entry on the waitlist.", errorType = "not_found" });

        var (before, rewarded) = (applicant.Status, false);
        if (before != status)
        {
            if (before != expected)
                return Conflict(new { message = $"Somebody answered this entry in the meantime. It is {(before == "reviewing" ? "under review" : before)} now.", errorType = "changed" });
            // One person brings one free month: the member who has it keeps it, as when the CRM opens an account.
            if (status == "accepted" && !string.IsNullOrEmpty(applicant.ReferrerMemberId)
                && (await _applicants.ListByEmailAsync(applicant.Email, ct)).FirstOrDefault(a => a.Status == "accepted" && !string.IsNullOrEmpty(a.ReferrerMemberId)) is { } credited)
                return Conflict(new { message = $"{credited.ReferrerName} has the free month for this person already.", errorType = "already_credited" });
            rewarded = await _referrals.AnswerAsync(applicant, status, HttpContext.GetAdmin()!.MemberId, ct);
        }
        return Ok(new { id = applicant.Id, name = $"{applicant.FirstName} {applicant.LastName}".Trim(), before, status, changed = before != status, rewarded });
    }

    /// <summary>
    /// The same for an entry of the waitlist. A referral is credited to whoever referred this email
    /// address, so a wrong one also costs a member their free month.
    /// </summary>
    [HttpPatch("applicants/{id}/contact")]
    [AnswersRefusals]
    public async Task<object> ChangeApplicantContact(string id, [FromBody] ChangeApplicantContactRequest body, CancellationToken ct)
    {
        using var turn = await _referrals.TurnAsync(ct);
        var applicant = await _applicants.GetByIdAsync(id, ct) ?? throw new Refusal("not_found", "There is no such entry on the waitlist.", StatusCodes.Status404NotFound);
        var before = Contact.Of(applicant);
        var after = before.With(body, applicant.UpdatedAt);
        if (after is not null)
        {
            after.Put(applicant);
            await _applicants.UpsertAsync(applicant, ct);
        }
        return new { id = applicant.Id, name = $"{applicant.FirstName} {applicant.LastName}".Trim(), changed = after is not null, version = applicant.UpdatedAt, before };
    }

    /// <summary>
    /// A referral that a member passed on to the team by word of mouth, recorded like one from the
    /// public form: the member sees it, the CRM gets a lead, and the person is told nothing. The
    /// same once more is neither a second referral nor a second lead.
    /// </summary>
    [HttpPost("referrals")]
    [AnswersRefusals]
    public async Task<object> RecordReferral([FromBody] RecordReferralRequest body, CancellationToken ct)
    {
        var language = Look.Choice("language", body.Language, "fr", "en") ?? "fr";
        if (MeetingRules.OneLine(body.Email).Length == 0) throw new Refusal("invalid_contact", "An email address is needed: a referral is credited by it.");
        var person = Contact.Of(new Applicant()).With(new ChangeApplicantContactRequest { FirstName = body.FirstName, LastName = body.LastName, Email = body.Email, Phone = body.Phone }, "")!;
        var (name, email) = ($"{person.FirstName} {person.LastName}".Trim(), person.Email!);
        var by = await _members.GetByIdAsync(body.MemberId ?? "", ct) ?? throw new Refusal("not_found", "There is no such member.", StatusCodes.Status404NotFound);
        var recorded = await _members.GetByEmailAsync(email, ct) is null
            ? await _referrals.RecordPendingAsync(by, person.FirstName, person.LastName, email, person.Phone, language, ct)
            : null;
        if (recorded is null) throw new Refusal("already_member", "A member has this address already. Who referred them is set in the CRM.", StatusCodes.Status409Conflict);

        var crmTold = false;
        try
        {
            if (recorded.Changed) crmTold = (await _webhook.PostLeadAsync(LeadPayload.Referred(name, email, person.Phone, by, language), CancellationToken.None)).Ok;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Referral lead webhook failed for applicant {Id}", recorded.Entry.Id);
        }

        var others = (await _applicants.ListByEmailAsync(email, ct)).Where(a => a.ReferrerMemberId.Length > 0 && a.ReferrerMemberId != by.Id).Select(a => a.ReferrerName).Distinct().ToList();
        return new
        {
            id = recorded.Entry.Id,
            name = $"{recorded.Entry.FirstName} {recorded.Entry.LastName}".Trim(),
            status = recorded.Entry.Status,
            changed = recorded.Changed,
            newEntry = recorded.NewEntry,
            referredBy = $"{by.FirstName} {by.LastName}".Trim(),
            alsoReferredBy = others.Count > 0 ? others : null,
            crmTold,
        };
    }

    [HttpDelete("applicants/{id}")]
    public async Task<IActionResult> DeleteApplicant(string id, CancellationToken ct)
    {
        using var turn = await _referrals.TurnAsync(ct);
        var applicant = await _applicants.GetByIdAsync(id, ct);
        if (applicant is null) return NotFound(new { message = "Applicant not found." });

        await _applicants.DeleteAsync(applicant.Id, ct);
        _logger.LogInformation("Admin deleted applicant {Id}", applicant.Id);
        return Ok(new { ok = true, id = applicant.Id });
    }

    private async Task<Member?> ResolveReferrerAsync(string? memberId, string? referralCode, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(memberId))
            return await _members.GetByIdAsync(memberId.Trim(), ct);
        if (!string.IsNullOrWhiteSpace(referralCode))
            return await _members.GetByReferralCodeAsync(referralCode.Trim(), ct);
        return null;
    }

    private Task AwardIfAcceptedAsync(Applicant applicant, Member referrer, bool becomingAccepted, CancellationToken ct)
    {
        if (!becomingAccepted || applicant.BonusAwarded) return Task.CompletedTask;
        referrer.SuccessfulReferrals += 1;
        referrer.BonusPoints += _auth.ReferralBonusPoints;
        applicant.BonusAwarded = true;
        return Task.CompletedTask;
    }

    private async Task<string> GenerateUniqueReferralCodeAsync(CancellationToken ct)
    {
        // Three characters after "P46-" while those are plentiful; one more for each round of
        // ten draws that all came back taken, so a crowded club still gets a code quickly. The
        // lookup matches old "PAV-" codes too, so no new code takes an old one's characters.
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var code = PasswordHasher.GenerateReferralCode(PasswordHasher.ReferralCodeLength + attempt / 10);
            if (await _members.GetByReferralCodeAsync(code, ct) is null) return code;
        }
        return PasswordHasher.GenerateReferralCode(8);
    }
}
