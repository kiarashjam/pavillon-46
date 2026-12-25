using System.Text.Json.Serialization;

namespace Pavillon46.Api.Models;

// ---------------------------------------------------------------------------
// Domain entities (persisted in Azure Table Storage, with file / in-memory
// fallback — see MemberStore / ApplicantStore). Kept as plain POCOs so they can
// be JSON-serialized for the fallback stores and mapped to/from TableEntity.
// ---------------------------------------------------------------------------

public class Member
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Title { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string City { get; set; } = "";
    public string Country { get; set; } = "";
    public string ContractRef { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Role { get; set; } = "member";
    public string Status { get; set; } = "active";
    public string ReferralCode { get; set; } = "";
    public string PreferredLanguage { get; set; } = "fr";
    public int ReferralCount { get; set; }
    public int SuccessfulReferrals { get; set; }
    public int BonusPoints { get; set; }
    public bool MustChangePassword { get; set; }
    // Bumped every time PasswordHash changes (reset, admin reset, self-change).
    // Embedded in issued auth tokens as `pv`; a token whose pv doesn't match the
    // current row is rejected by MemberAuthorizeFilter, so a password change
    // logs out every existing session.
    public int PasswordVersion { get; set; }
    // Newsletter opt-out flag. Default false — members are invitation-only and
    // expect newsletters. Flipped true by the public unsubscribe link, back to
    // false by the dashboard resubscribe button.
    public bool NewsletterOptOut { get; set; }

    // When the membership starts, as "yyyy-MM-dd", or "" when nobody said.
    // MembershipStartUndetermined marks a start that is known to be still
    // undecided ("to be confirmed"), as opposed to simply never recorded.
    public string MembershipStartDate { get; set; } = "";
    public bool MembershipStartUndetermined { get; set; }

    // Where the account came from: "" for an account an admin created (and
    // every account made before this field existed), "cadence" for one opened
    // by the CadenceE CRM when a deal was won (CadenceIntegrationController).
    public string Source { get; set; } = "";

    // The CadenceE handoff that last touched this account, and where to report
    // on it. The callback token is a credential for that one handoff: it is
    // never returned by any endpoint and never logged.
    public string CrmOnboardingId { get; set; } = "";
    public string CrmDealId { get; set; } = "";
    public string CrmCallbackUrl { get; set; } = "";
    public string CrmCallbackToken { get; set; } = "";
    // Set once "password_set" has been queued for the current handoff, so a
    // later password reset does not report it again.
    public bool CrmPasswordSetReported { get; set; }

    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string LastLoginAt { get; set; } = "";
}

// A single-use, short-lived credential issued when a member asks to reset their
// password. Stored hash-only — the raw token never touches disk. Multiple rows
// may exist per member but at most one is ever "live" (see PasswordResetTokenStore).
public class PasswordResetToken
{
    // Same value as TokenHash. JsonTableStore<T> uses this as the RowKey.
    public string Id { get; set; } = "";
    // Hex-lowercase SHA-256 of the raw base64url token. Canonical case.
    public string TokenHash { get; set; } = "";
    // Subject id: Member.Id or Admin.Id, depending on Audience. Case-preserved.
    public string MemberId { get; set; } = "";
    // "member" (default, including legacy rows) or "admin". Prevents a token
    // issued for one identity from being redeemed against the other store.
    public string Audience { get; set; } = "member";
    // Snapshot of the subject's email at issuance time (lowercased). Useful for
    // audit context when the account later changes email.
    public string Email { get; set; } = "";
    // ISO-8601 UTC.
    public string CreatedAtUtc { get; set; } = "";
    public string ExpiresAtUtc { get; set; } = "";
    // ISO-8601 UTC when the token was burned; null while live.
    public string? UsedAtUtc { get; set; }
    // "consumed" | "superseded" | "password_changed" | "brute_force" | null.
    public string? UsedReason { get; set; }
    // Salted-hash of the requesting IP (see ActivityController.HashIp pattern).
    public string? RequestIp { get; set; }
    // Truncated to 200 chars.
    public string? RequestUserAgent { get; set; }

    public bool IsAdminAudience() =>
        string.Equals(Audience, "admin", StringComparison.OrdinalIgnoreCase);
}

public class Applicant
{
    // What the site itself writes as the message of somebody who wrote none.
    public const string JoinedOnTheSite = "Joined the waitlist on pavillon46.ch.", ReferredInTheCrm = "Referred in CadenceE.";

    public string Id { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string City { get; set; } = "";
    public string Message { get; set; } = "";
    // The personal referral code of the member who referred this applicant.
    public string ReferralCode { get; set; } = "";
    // A unique reference generated per application (shown to the member as proof).
    public string ApplicationCode { get; set; } = "";
    public string ReferrerMemberId { get; set; } = "";
    public string ReferrerName { get; set; } = "";
    public string ReferrerEmail { get; set; } = "";
    // pending | reviewing | accepted | declined. "declined" is also how a referral ends when the
    // club credits another member's referral of the same person (ReferralLedger); the referring
    // member's portal shows it as "Not retained", naming nobody.
    public string Status { get; set; } = "pending";
    // When the status last changed, and the id of the administrator who changed it: empty when the
    // club did it in the CRM. Rows from before these fields have neither.
    public string StatusChangedAt { get; set; } = "";
    public string StatusChangedBy { get; set; } = "";
    public bool BonusAwarded { get; set; }
    public string PreferredLanguage { get; set; } = "fr";
    // Set when a member's referral was attached to a waitlist applicant who had signed up on
    // their own: what the member typed, which is all their portal shows of this row.
    public ReferralAsTyped? AsReferred { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

/// <summary>
/// A referral as the referring member typed it, kept on a waitlist applicant's own row when the
/// referral is attached to it. The member's portal shows this instead of the row, so the
/// referral looks exactly like one that made a new row: the form never reveals that the person
/// was already known (security rule 1).
/// </summary>
public class ReferralAsTyped
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string City { get; set; } = "";
    public string Message { get; set; } = "";
    public string ReferredAt { get; set; } = "";
}

// ---------------------------------------------------------------------------
// Requests
// ---------------------------------------------------------------------------

public record LoginRequest(string? Email, string? Password);

public record UpdateProfileRequest(
    string? FirstName,
    string? LastName,
    string? Phone,
    string? City,
    string? Country,
    string? PreferredLanguage
);

public record ReferralRequest(
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? City,
    string? Message,
    string? Language
);

public record CreateMemberRequest(
    string? Title,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? City,
    string? Country,
    string? ContractRef,
    string? Notes,
    string? Language,
    bool SendEmail
);

public record SendCredentialsRequest(string? MemberId, string? Email, string? Password);

public record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

// PUT /api/members/me/interests (MemberInterestsController). Every option the
// member chose, as the catalogue spells them; [] for none. A body without the
// list is refused rather than read as "none".
public record SaveInterestsRequest(List<string?>? Interests);

public record ForgotPasswordRequest(string? Email);

public record ResetPasswordRequest(string? Token, string? NewPassword);

public record UpdateMemberRequest(
    string? Title,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? City,
    string? Country,
    string? ContractRef,
    string? Notes,
    string? Language,
    string? Status,
    // "yyyy-MM-dd", or "" to clear it. Setting a date clears "undetermined".
    string? MembershipStartDate = null,
    bool? MembershipStartUndetermined = null
);

public record UpdateApplicantRequest(
    string? Status,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? City,
    string? Message,
    string? ReferrerMemberId,
    string? ReferralCode
);

// One answer to one entry of the waitlist: any other field is refused. Expected is the status that
// the caller saw, so that nobody takes back what a colleague has just answered.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record AnswerApplicantRequest(string? Status, string? Expected);

// A referral that a member passed on to the team. The email is needed: a referral is kept and credited by it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record RecordReferralRequest(string? MemberId, string? FirstName, string? LastName, string? Email, string? Phone, string? Language);

// How somebody is reached, corrected. What is left out stays, "" empties it, and any other field is refused.
public abstract class ChangeContactRequest
{
    // The UpdatedAt of the row that the caller read: a colleague may have saved since.
    public string? Version { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Phone { get; set; }
    public string? City { get; set; }
}

// No email here: a member signs in with it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ChangeMemberContactRequest : ChangeContactRequest
{
    public string? Country { get; set; }
    public string? Language { get; set; }
    // A day as yyyy-MM-dd, "to be confirmed" or "not recorded", as the answers for Claude say it.
    public string? MembershipStarts { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ChangeApplicantContactRequest : ChangeContactRequest
{
    public string? Email { get; set; }
}

public record CreateApplicantRequest(
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? City,
    string? Message,
    string? ReferrerMemberId,
    string? ReferralCode,
    string? Status,
    string? Language
);

public record CreateAdminRequest(
    string? Title,
    string? FirstName,
    string? LastName,
    string? Email,
    bool SendEmail
);

public record UpdateAdminRequest(
    string? Title,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Status
);

// ---------------------------------------------------------------------------
// Responses (camelCased by the global JSON options)
// ---------------------------------------------------------------------------

public class MemberDto
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Title { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string City { get; set; } = "";
    public string Country { get; set; } = "";
    public string Role { get; set; } = "member";
    public string Status { get; set; } = "active";
    public string ReferralCode { get; set; } = "";
    public string PreferredLanguage { get; set; } = "fr";
    public int ReferralCount { get; set; }
    public int SuccessfulReferrals { get; set; }
    public int BonusPoints { get; set; }
    public bool MustChangePassword { get; set; }
    public bool NewsletterOptOut { get; set; }
    public string MembershipStartDate { get; set; } = "";
    public bool MembershipStartUndetermined { get; set; }
    public string Source { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string LastLoginAt { get; set; } = "";

    public static MemberDto From(Member m) => new()
    {
        Id = m.Id,
        Email = m.Email,
        Title = m.Title,
        FirstName = m.FirstName,
        LastName = m.LastName,
        Phone = m.Phone,
        City = m.City,
        Country = m.Country,
        Role = m.Role,
        Status = m.Status,
        ReferralCode = m.ReferralCode,
        PreferredLanguage = m.PreferredLanguage,
        ReferralCount = m.ReferralCount,
        SuccessfulReferrals = m.SuccessfulReferrals,
        BonusPoints = m.BonusPoints,
        MustChangePassword = m.MustChangePassword,
        NewsletterOptOut = m.NewsletterOptOut,
        MembershipStartDate = m.MembershipStartDate,
        MembershipStartUndetermined = m.MembershipStartUndetermined,
        Source = m.Source,
        CreatedAt = m.CreatedAt,
        LastLoginAt = m.LastLoginAt,
    };
}

public class LoginResponse
{
    public string Token { get; set; } = "";
    public string ExpiresAt { get; set; } = "";
    public MemberDto Member { get; set; } = new();
}

// GET /api/members/me/interests. Names and options are CadenceE's, as the club
// typed them. Available is false while CadenceE is not configured here or the
// club has no interests yet; every list is then empty.
public class MemberInterestsResponse
{
    public bool Available { get; set; }
    public List<InterestFamilyDto> Families { get; set; } = new();
    public List<string> OtherOptions { get; set; } = new();
    public List<string> Selected { get; set; } = new();
}

public class InterestFamilyDto
{
    public string Name { get; set; } = "";
    public List<string> Options { get; set; } = new();
}

// PUT /api/members/me/interests: "updated" or "unchanged", and the interests now.
public class SaveInterestsResponse
{
    public string Result { get; set; } = "";
    public List<string> Interests { get; set; } = new();
}

public class CreateMemberResponse
{
    public MemberDto Member { get; set; } = new();
    // Plaintext password returned ONCE so the admin can copy it or trigger the
    // credentials email. It is never stored in plaintext.
    public string Password { get; set; } = "";
    public bool EmailSent { get; set; }
    public string? EmailError { get; set; }
}

public class ApplicantDto
{
    public string Id { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string City { get; set; } = "";
    public string Message { get; set; } = "";
    public string ReferralCode { get; set; } = "";
    public string ApplicationCode { get; set; } = "";
    public string ReferrerMemberId { get; set; } = "";
    public string ReferrerName { get; set; } = "";
    public string ReferrerEmail { get; set; } = "";
    public string Status { get; set; } = "pending";
    public bool BonusAwarded { get; set; }
    public string CreatedAt { get; set; } = "";

    public static ApplicantDto From(Applicant a) => new()
    {
        Id = a.Id,
        FirstName = a.FirstName,
        LastName = a.LastName,
        Email = a.Email,
        Phone = a.Phone,
        City = a.City,
        Message = a.Message,
        ReferralCode = a.ReferralCode,
        ApplicationCode = a.ApplicationCode,
        ReferrerMemberId = a.ReferrerMemberId,
        ReferrerName = a.ReferrerName,
        ReferrerEmail = a.ReferrerEmail,
        Status = a.Status,
        BonusAwarded = a.BonusAwarded,
        CreatedAt = a.CreatedAt,
    };

    /// <summary>
    /// The row as the referring member may see it in their portal: what they typed, when the
    /// referral was attached to someone's own waitlist row (<see cref="Applicant.AsReferred"/>).
    /// </summary>
    public static ApplicantDto ForReferrer(Applicant a)
    {
        var dto = From(a);
        if (a.AsReferred is { } typed)
        {
            dto.FirstName = typed.FirstName;
            dto.LastName = typed.LastName;
            dto.Email = typed.Email;
            dto.Phone = typed.Phone;
            dto.City = typed.City;
            dto.Message = typed.Message;
            dto.CreatedAt = typed.ReferredAt;
        }
        return dto;
    }
}

public class ReferralResponse
{
    public ApplicantDto Applicant { get; set; } = new();
    public string ReferralCode { get; set; } = "";
    public string ApplicationCode { get; set; } = "";
    public string ShareUrl { get; set; } = "";
}

public class MemberReferralsResponse
{
    public List<ApplicantDto> Applicants { get; set; } = new();
    public string ReferralCode { get; set; } = "";
    public string ShareUrl { get; set; } = "";
    public int Total { get; set; }
    public int Pending { get; set; }
    public int Accepted { get; set; }
    public int BonusPoints { get; set; }
}

public class MemberAnnouncement
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string Tag { get; set; } = "";
    public string TitleFr { get; set; } = "";
    public string TitleEn { get; set; } = "";
    public string BodyFr { get; set; } = "";
    public string BodyEn { get; set; } = "";
}

public class AnnouncementDto
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string Tag { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
}

// Resolved identity attached to the request by MemberAuthorizeFilter.
public class MemberPrincipal
{
    public string MemberId { get; set; } = "";
    public string Email { get; set; } = "";
    public string Role { get; set; } = "member";
    // Copied from the token payload. The filter compares this against
    // Member.PasswordVersion to reject tokens issued before the current
    // password. 0 = pre-versioning token, which matches a member that has
    // never had their password changed since the feature landed.
    public int PasswordVersion { get; set; }

    // 1970 for a session from before this was recorded.
    public DateTimeOffset IssuedAt { get; set; }

    // Only in an administrator's session for Claude (AssistantGate): the
    // connection it belongs to, and "read" or "change".
    public string ConnectionId { get; set; } = "";
    public string Access { get; set; } = "";

    [JsonIgnore]
    public bool IsAdmin => string.Equals(Role, "admin", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsAssistant => Role == AssistantConnection.SessionRole;
}

// ---------------------------------------------------------------------------
// Admin accounts — a separate identity from members. Admins manage members,
// referrals and analytics; they never appear in the member list and cannot use
// the member dashboard. They reuse the same PBKDF2 hashing + signed-token +
// forced-first-login-reset machinery as members.
// ---------------------------------------------------------------------------

public class Admin
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Title { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Role { get; set; } = "admin";
    public string Status { get; set; } = "active";
    // Temporary password set at seed/reset time → force a change on first login.
    public bool MustChangePassword { get; set; }
    // Bumped on every password change. Embedded in admin tokens as `pv` so a
    // reset logs out every existing admin session (same as Member.PasswordVersion).
    public int PasswordVersion { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string LastLoginAt { get; set; } = "";

    /// <summary>
    /// Blank / missing status is treated as active so legacy rows match
    /// <see cref="AdminDto.From"/> and can still sign in or reset a password.
    /// </summary>
    public bool IsActive() =>
        string.IsNullOrWhiteSpace(Status)
        || string.Equals(Status, "active", StringComparison.OrdinalIgnoreCase);
}

public class AdminDto
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Title { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Role { get; set; } = "admin";
    public string Status { get; set; } = "active";
    public bool MustChangePassword { get; set; }
    public string CreatedAt { get; set; } = "";
    public string LastLoginAt { get; set; } = "";

    public static AdminDto From(Admin a) => new()
    {
        Id = a.Id,
        Email = a.Email,
        Title = a.Title,
        FirstName = a.FirstName,
        LastName = a.LastName,
        Role = a.Role,
        Status = string.IsNullOrWhiteSpace(a.Status) ? "active" : a.Status,
        MustChangePassword = a.MustChangePassword,
        CreatedAt = a.CreatedAt,
        LastLoginAt = a.LastLoginAt,
    };
}

public class CreateAdminResponse
{
    public AdminDto Admin { get; set; } = new();
    public string Password { get; set; } = "";
    public bool EmailSent { get; set; }
    public string? EmailError { get; set; }
}

public class AdminLoginResponse
{
    public string Token { get; set; } = "";
    public string ExpiresAt { get; set; } = "";
    public AdminDto Admin { get; set; } = new();
}
