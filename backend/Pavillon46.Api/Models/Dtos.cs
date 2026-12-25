using System.Text.Json.Serialization;

namespace Pavillon46.Api.Models;

public record WaitlistSubmitRequest(
    string? FirstName,
    string? LastName,
    string? CountryCode,
    string? PhoneNumber,
    string? EmailAddress,
    string? PostalCode,
    string? HearAboutKey,
    string? HearAboutOther,
    string? Language,
    string? ReferralCode = null
);

/// <summary>
/// <c>Language</c> is the waitlist page's language, so the SMS code reads in it: "en" sends it in
/// English, anything else (or nothing) in French. Without it, Twilio would pick the language from
/// the number's country, which is German for every +41 number.
/// </summary>
public record SendVerificationRequest(string? CountryCode, string? PhoneNumber, string? Language = null);

public record VerifyCodeRequest(string? CountryCode, string? PhoneNumber, string? Code);

public class ActivityLogRequest
{
    public string? Type { get; set; }
    public string? Path { get; set; }
    public string? SessionId { get; set; }
    public string? Ts { get; set; }
    // With the first page of a visit: the site it came from, or "direct".
    public string? Referrer { get; set; }
    public ActivityElement? Element { get; set; }
}

public class ActivityElement
{
    public string? Tag { get; set; }
    public string? Id { get; set; }
    public string? Text { get; set; }
}

public class ActivityEvent
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "page_view";
    public string Path { get; set; } = "/";
    public string Ts { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public string Referrer { get; set; } = "";
    public string IpHash { get; set; } = "";
    public ActivityElement Element { get; set; } = new();
}

public class ActivityReportFilters
{
    public string? From { get; set; }
    public string? To { get; set; }
    public string Type { get; set; } = "all";
    public string Path { get; set; } = "";
    public int Limit { get; set; } = 300;
    // The partitions (UTC days) to read on Azure, as an OData filter. Null reads the whole log.
    public string? Days { get; set; }
}

public class ActivityReport
{
    public List<ActivityEvent> Events { get; set; } = new();
    public ActivitySummary Summary { get; set; } = new();
    public ActivityMeta Meta { get; set; } = new();
    public string Storage { get; set; } = "memory";
}

public class ActivitySummary
{
    public int TotalEvents { get; set; }
    public int PageViews { get; set; }
    public int Clicks { get; set; }
    public int UniqueSessions { get; set; }
    public List<RankedPath> TopPages { get; set; } = new();
    public List<RankedLabel> TopClicks { get; set; } = new();
}

public class ActivityMeta
{
    public int ScannedEvents { get; set; }
    public int? MaxScan { get; set; }
    public bool Truncated { get; set; }
    public string? LatestEventTs { get; set; }
    public string? OldestEventTs { get; set; }
}

public record RankedPath(string Path, int Count);
public record RankedLabel(string Label, int Count);
public record RankedReferrer(string Referrer, int Count);

public record LeadPayload(
    string Name,
    string Email,
    string Phone,
    [property: JsonPropertyName("companyName")] string CompanyName,
    string Source,
    [property: JsonPropertyName("referredBy")] string? ReferredBy = null,
    [property: JsonPropertyName("referrerEmail")] string? ReferrerEmail = null,
    // The referrer's own code (P46-7KQ), so the CRM shows which code brought the lead in.
    [property: JsonPropertyName("referralCode")] string? ReferralCode = null,
    // The person's communication language, "fr" or "en": the visitor's on a waitlist sign-up,
    // the one the referring member chose (or the person's own, when known here) on a referral.
    [property: JsonPropertyName("language")] string? Language = null
)
{
    /// <summary>Somebody whom a member referred.</summary>
    public static LeadPayload Referred(string name, string email, string phone, Member by, string language) =>
        new(name, email, phone, "", "Referral from pavillon46.ch", $"{by.FirstName} {by.LastName}".Trim(), by.Email, by.ReferralCode, language);
}

public class WebhookResult
{
    public bool Ok { get; set; }
    public bool Attempted { get; set; }
    public bool Skipped { get; set; }
    public string? Reason { get; set; }
    public int? HttpStatus { get; set; }
    public string? DestinationHost { get; set; }
    public string? Error { get; set; }
    public string? Summary { get; set; }
}
