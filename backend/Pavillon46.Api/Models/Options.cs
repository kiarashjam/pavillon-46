namespace Pavillon46.Api.Models;

public class SendGridOptions
{
    public string ApiKey { get; set; } = "";
    public string FromEmail { get; set; } = "";
    public string FromName { get; set; } = "Pavillon 46";
    public string AdminEmail { get; set; } = "";

    public string ResolvedApiKey() => (ApiKey ?? "").Trim();

    /// <summary>
    /// Prefer FROM_EMAIL; fall back to ADMIN_EMAIL so a single verified sender
    /// in Azure is enough for reset mail.
    /// </summary>
    public string ResolvedFromEmail()
    {
        var from = (FromEmail ?? "").Trim();
        if (!string.IsNullOrEmpty(from)) return from;
        return (AdminEmail ?? "").Trim();
    }

    public string ResolvedFromName()
    {
        var name = (FromName ?? "").Trim();
        return string.IsNullOrEmpty(name) ? "Pavillon 46" : name;
    }

    public bool IsConfigured() =>
        !string.IsNullOrEmpty(ResolvedApiKey()) && !string.IsNullOrEmpty(ResolvedFromEmail());
}

public class TwilioOptions
{
    public string AccountSid { get; set; } = "";
    public string AuthToken { get; set; } = "";
    public string VerifyServiceSid { get; set; } = "";
}

public class LeadsWebhookOptions
{
    public string Url { get; set; } = "https://aci-api-we-rwet2c.azurewebsites.net/api/webhook/leads";
    public string ApiKey { get; set; } = "";
    public int TimeoutMs { get; set; } = 15000;
}

public class ActivityOptions
{
    public bool Enabled { get; set; } = true;
    public string ReportKey { get; set; } = "1234";
    public string IpSalt { get; set; } = "pavillon46-activity";
    public string DailyReportTo { get; set; } = "pierre.boissart@pavillon46.ch";
    public int MaxInMemoryEvents { get; set; } = 50000;
    public int MaxReportLimit { get; set; } = 50000;
    public int MaxScan { get; set; } = 250000;
    public string FilePath { get; set; } = "";
    public bool DisableFileStorage { get; set; }
}

/// <summary>
/// Application Insights (Monitoring/MonitoringSetup.cs). Populated from
/// <c>APPLICATIONINSIGHTS_CONNECTION_STRING</c> in <c>Program.MapLegacyEnvVars</c>,
/// or the <c>ApplicationInsights:ConnectionString</c> setting. Empty: the SDK is not
/// registered, so nothing is collected or sent.
/// </summary>
public class ApplicationInsightsOptions
{
    public string ConnectionString { get; set; } = "";

    public bool IsConfigured() => !string.IsNullOrWhiteSpace(ConnectionString);
}

public class AzureStorageOptions
{
    public string ConnectionString { get; set; } = "";
    public string TableName { get; set; } = "ActivityEvents";
    public string MembersTableName { get; set; } = "Members";
    public string ApplicantsTableName { get; set; } = "Applicants";
    public string AdminsTableName { get; set; } = "Admins";
    public string PasswordResetTokensTableName { get; set; } = "PasswordResetTokens";
    public string NewslettersTableName { get; set; } = "Newsletters";
    public string CadenceEventsTableName { get; set; } = "CadenceEvents";
    // Meeting settings, day overrides and bookings, one partition each.
    public string MeetingsTableName { get; set; } = "Meetings";
    public string AssistantConnectionsTableName { get; set; } = "AssistantConnections";
}

/// <summary>
/// The CadenceE CRM's onboarding handoff (CadenceIntegrationController): when a
/// deal is won there, the CRM posts the new member here, signed with a secret
/// both sides share. Populated from <c>CADENCE_ONBOARDING_SECRET</c>,
/// <c>CADENCE_SIGNATURE_TOLERANCE_SECONDS</c> and
/// <c>CADENCE_WELCOME_LINK_TTL_HOURS</c> in <c>Program.MapLegacyEnvVars</c>; the
/// meeting booking also uses the secret, and <c>CADENCE_ORGANIZATION_ID</c> and
/// <c>CADENCE_CRM_URL</c> (MeetingCrmNotifier).
/// </summary>
public class CadenceOptions
{
    // The signing secret the CRM shows once, in Settings → Welcome & portal.
    // No default on purpose: empty means the endpoint is off, in every
    // environment, since anyone holding the secret can open member accounts.
    public string OnboardingSecret { get; set; } = "";

    // How far a handoff's signed timestamp may be from now. A captured post
    // replayed later than this is refused.
    public int SignatureToleranceSeconds { get; set; } = 300;

    // Lifetime of the set-password link in the welcome email. Longer than a
    // reset link (PasswordResetTtlMinutes): a new member may not open the
    // email the day it arrives. Clamped to 1 hour … 30 days.
    public int WelcomeLinkTtlHours { get; set; } = 168;

    // Shorter than this, a secret is treated as not configured: the CRM makes
    // 64-character ones, and a short one can be guessed.
    public const int MinimumSecretLength = 32;

    public bool IsConfigured() => (OnboardingSecret ?? "").Trim().Length >= MinimumSecretLength;

    // Meeting bookings without an invitation (walk-ins): with both set, they are
    // reported to {CrmUrl}/api/public/meetings like invited ones, under this
    // workspace id, so the CRM keeps their time and message. Without them they
    // go to the leads webhook. CrmUrl is the CRM's base URL without /api.
    public string OrganizationId { get; set; } = "";
    public string CrmUrl { get; set; } = "";
}

/// <summary>
/// Configuration for the newsletter module — the HMAC used to sign unsubscribe
/// links, the Anthropic credentials used by the AI draft endpoint, the Unsplash
/// key used to resolve the AI-picked cover photo, and the bulk-send batch cap.
/// Populated from the legacy env vars
/// <c>NEWSLETTER_UNSUBSCRIBE_SECRET</c>, <c>ANTHROPIC_API_KEY</c>,
/// <c>ANTHROPIC_MODEL</c>, <c>UNSPLASH_ACCESS_KEY</c> and
/// <c>NEWSLETTER_BATCH_SIZE</c> in <c>Program.MapLegacyEnvVars</c>.
/// </summary>
public class NewsletterOptions
{
    // HMAC secret used to sign unsubscribe tokens (see UnsubscribeTokenService).
    // The dev default is fine locally; production MUST override via
    // NEWSLETTER_UNSUBSCRIBE_SECRET so the token domain is isolated from the
    // app-wide session secret. Empty falls back to a dev value.
    public string UnsubscribeSecret { get; set; } = "pavillon46-dev-newsletter-unsubscribe-secret-change-me";

    // Anthropic credentials for the AI drafting endpoint. Empty ApiKey => the
    // /draft-ai endpoint returns a 502 ai_upstream (no calls made).
    public string AnthropicApiKey { get; set; } = "";
    public string AnthropicModel { get; set; } = "claude-sonnet-5";
    public string AnthropicApiUrl { get; set; } = "https://api.anthropic.com/v1/messages";
    public int AnthropicTimeoutMs { get; set; } = 45000;

    // --- Unsplash cover lookup ----------------------------------------------
    // The Unsplash application's ACCESS key (the public half of the pair, sent
    // as "Authorization: Client-ID <key>"), used server-side only to turn the
    // AI's search phrase into one concrete, permanent images.unsplash.com URL.
    // Empty => NewsletterAiService resolves no cover at all: the draft comes
    // back with the search keyword and an EMPTY CoverImageUrl, plus a status
    // saying why, so the admin picks the photograph by hand. Nothing is ever
    // fabricated, and the key itself never reaches a client.
    public string UnsplashAccessKey { get; set; } = "";
    public string UnsplashSearchUrl { get; set; } = "https://api.unsplash.com/search/photos";

    // Cover lookup is a nice-to-have next to the copy, so it gets a short leash;
    // a slow or dead Unsplash must never hold up (or fail) a draft. Floor 1000ms.
    public int UnsplashTimeoutMs { get; set; } = 4000;

    /// <summary>
    /// Access key from configuration (<c>Newsletter:UnsplashAccessKey</c>),
    /// falling back to the raw <c>UNSPLASH_ACCESS_KEY</c> environment variable so
    /// the documented env var works whether or not
    /// <c>Program.MapLegacyEnvVars</c> has a Map() line for it yet. Trimmed;
    /// empty means "not configured".
    /// </summary>
    public string ResolvedUnsplashAccessKey()
    {
        var key = (UnsplashAccessKey ?? "").Trim();
        if (!string.IsNullOrEmpty(key)) return key;
        return (Environment.GetEnvironmentVariable("UNSPLASH_ACCESS_KEY") ?? "").Trim();
    }

    // SendGrid caps a single message at 1000 personalizations. Chunking is
    // enforced at min(MaxRecipientsPerBatch, 1000) so config can only shrink it.
    public int MaxRecipientsPerBatch { get; set; } = 1000;

    // Between the first attempt and the retry inside NewsletterSender.
    public int RetryDelayMs { get; set; } = 500;

    // How long a send claim (Newsletter.SendClaimedAtUtc) blocks further sends
    // of the same newsletter. A send in flight holds the claim; a crashed or
    // killed send leaves it behind, and this window is what frees the newsletter
    // again without manual intervention. Long enough to cover the slowest
    // realistic dispatch, short enough that an admin is not locked out for the
    // afternoon. Clamped to 1…1440 minutes by the controller.
    public int SendClaimStaleMinutes { get; set; } = 30;

    // Language picked for test-mode recipients when no member row is available.
    public string DefaultTestLanguage { get; set; } = "fr";
}

public class SiteOptions
{
    public string Url { get; set; } = "https://pavillon46.ch";

    /// <summary>Public origin with no trailing slash. Falls back to the live site.</summary>
    public string Origin()
    {
        var url = (Url ?? "").Trim();
        if (string.IsNullOrEmpty(url)) url = "https://pavillon46.ch";
        return url.TrimEnd('/');
    }

    public string Page(string path) => $"{Origin()}/{path.TrimStart('/')}";

    /// <summary>
    /// The site that a visit came from, or "direct". Null when this row does not say: only the first page of a visit does,
    /// and rows from before that name our own site.
    /// </summary>
    public string? CameFrom(ActivityEvent view)
    {
        static string Bare(string host) => host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
        var site = Bare(view.Referrer);
        if (site is "" or "internal") return null;
        return Uri.TryCreate(Origin(), UriKind.Absolute, out var own) && site == Bare(own.Host) ? null : site;
    }
}

public class AuthOptions
{
    // HMAC secret used to sign member session tokens. Override in production via
    // AUTH_TOKEN_SECRET. The default is only suitable for local development.
    public string TokenSecret { get; set; } = "pavillon46-dev-token-secret-change-me";
    public int TokenTtlHours { get; set; } = 72;

    // Legacy admin key — still accepted by the analytics report endpoint for the
    // daily-report cron / external tooling. The admin console itself now uses a
    // real admin account login (see AdminAuthController) rather than this key.
    public string AdminKey { get; set; } = "";

    // Hardcoded in Program.SeedInitialAdminAsync — do not point this at another
    // mailbox. ADMIN_SEED_EMAIL is ignored so a deploy cannot drop this account.
    public const string DefaultAdminSeedEmail = "kia@bonapp.group";
    public string AdminSeedEmail { get; set; } = DefaultAdminSeedEmail;

    // Optional. When blank, a one-time password is generated for the seed row.
    // Existing kia@bonapp.group rows are never overwritten on later boots.
    public string AdminSeedPassword { get; set; } = "";

    // Bonus points granted to the referrer when one of their referrals is
    // accepted as a member.
    public int ReferralBonusPoints { get; set; } = 100;

    // Lifetime of a password-reset token, in minutes. Short by design so a
    // leaked email screenshot has a narrow attack window; long enough for the
    // user to find and forward the email. Override via PASSWORD_RESET_TTL_MINUTES.
    public int PasswordResetTtlMinutes { get; set; } = 60;

    // Where to store the JSONL fallback files when Azure Storage is not
    // configured. Empty => ~/.pavillon46/.
    public string FilePath { get; set; } = "";
    public bool DisableFileStorage { get; set; }

    /// <summary>
    /// The session secret is empty, short, or a value anybody can read in this repository (the
    /// default above, the placeholder in .env.local.example): then anybody can sign a session.
    /// </summary>
    public bool HasPublicTokenSecret()
    {
        var secret = (TokenSecret ?? "").Trim();
        return secret.Length < 32
            || secret == new AuthOptions().TokenSecret
            || secret == "replace-with-a-long-random-secret";
    }
}

/// <summary>
/// Connecting Claude (AssistantController). Populated from <c>ASSISTANT_HUB_URL</c> and
/// <c>ASSISTANT_CHANGES</c> in <c>Program.MapLegacyEnvVars</c>.
/// </summary>
public class AssistantOptions
{
    // The server that connects Claude, such as https://hub.example.com: https, no path. Empty,
    // the default, keeps the door closed. The browser is never sent anywhere else with a code.
    public string HubUrl { get; set; } = "";

    // Off: every connection only looks things up, one that was made with changes too.
    public bool Changes { get; set; }

    /// <summary>
    /// Where the browser goes back to after "Allow" or "Cancel". Null while the door is closed,
    /// which it also is, whatever <see cref="HubUrl"/> says, while the session secret is public:
    /// anybody could sign an administrator's session and make a connection of ninety days with it.
    /// </summary>
    public string? BackUrl(AuthOptions auth)
    {
        if (auth.HasPublicTokenSecret() || !Uri.TryCreate((HubUrl ?? "").Trim(), UriKind.Absolute, out var uri)) return null;
        // Plain http only to try it out on one's own machine.
        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) return null;
        if (uri.PathAndQuery != "/" || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0) return null;
        return $"{uri.GetLeftPart(UriPartial.Authority)}/connect/back/pavillon";
    }
}

/// <summary>
/// Meeting booking (MeetingsController). Populated from
/// <c>MEETINGS_NOTIFY_EMAILS</c> and <c>MEETINGS_LINK_SECRET</c> in
/// <c>Program.MapLegacyEnvVars</c>.
/// </summary>
public class MeetingOptions
{
    // Who is told about each booking until an admin saves the meeting settings,
    // which then hold their own list. Comma- or semicolon-separated.
    public string NotifyEmails { get; set; } = "info@pavillon46.ch";

    // Signs the personal booking links this site emails waitlist applicants and
    // members (MeetingLinkTokenService). No default on purpose: empty falls back
    // to AUTH_TOKEN_SECRET, and outside Development a secret that is empty, a
    // repo default or shorter than 32 characters signs and accepts no link.
    public string LinkSecret { get; set; } = "";

    public List<string> DefaultNotifyEmails() =>
        (NotifyEmails ?? "")
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(e => e.Contains('@'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
