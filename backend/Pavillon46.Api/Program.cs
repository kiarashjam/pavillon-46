using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Assistant;
using Pavillon46.Api.Configuration;
using Pavillon46.Api.Models;
using Pavillon46.Api.Monitoring;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Load repo-root .env / .env.local (same files as the old Next.js app) before
// mapping legacy variable names into IConfiguration.
DotEnvLoader.LoadFromRepositoryRoot();
builder.Configuration.AddEnvironmentVariables();
MapLegacyEnvVars(builder.Configuration);

builder.Services.Configure<SendGridOptions>(builder.Configuration.GetSection("SendGrid"));
builder.Services.Configure<TwilioOptions>(builder.Configuration.GetSection("Twilio"));
builder.Services.Configure<LeadsWebhookOptions>(builder.Configuration.GetSection("LeadsWebhook"));
builder.Services.Configure<ActivityOptions>(builder.Configuration.GetSection("Activity"));
builder.Services.Configure<AzureStorageOptions>(builder.Configuration.GetSection("AzureStorage"));
builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection("Site"));
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection("Auth"));
builder.Services.Configure<NewsletterOptions>(builder.Configuration.GetSection("Newsletter"));
builder.Services.Configure<CadenceOptions>(builder.Configuration.GetSection("Cadence"));
builder.Services.Configure<AssistantOptions>(builder.Configuration.GetSection("Assistant"));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IActivityStore, ActivityStore>();
builder.Services.AddSingleton<IEmailService, EmailService>();
builder.Services.AddSingleton<IVerificationService, VerificationService>();
builder.Services.AddSingleton<IDailyReportService, DailyReportService>();
builder.Services.AddSingleton<IMemberStore, MemberStore>();
builder.Services.AddSingleton<IApplicantStore, ApplicantStore>();
builder.Services.AddSingleton<IReferralLedger, ReferralLedger>();
builder.Services.AddSingleton<IAdminStore, AdminStore>();
builder.Services.AddSingleton<IPasswordResetTokenStore, PasswordResetTokenStore>();
builder.Services.AddSingleton<INewsletterStore, NewsletterStore>();
builder.Services.AddSingleton<IUnsubscribeTokenService, UnsubscribeTokenService>();
// Stateless, and Markdig's pipeline is immutable after Build() — safe as a
// singleton, and it must be registered before NewsletterSender, which takes it.
builder.Services.AddSingleton<INewsletterEmailRenderer, NewsletterEmailRenderer>();
builder.Services.AddSingleton<INewsletterSender, NewsletterSender>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddSingleton<IAnnouncementService, AnnouncementService>();
builder.Services.AddSingleton<RateLimiter>(_ => new RateLimiter { MaxEvents = 30, WindowMs = 15_000 });
builder.Services.AddSingleton<KeyedRateLimiter>();
builder.Services.AddHttpClient<ILeadsWebhookService, LeadsWebhookService>();
builder.Services.AddHttpClient<INewsletterAiService, NewsletterAiService>();
// CadenceE CRM onboarding: the handoff endpoint's service, the processed-event
// record, and the background queue that reports progress back to the CRM.
builder.Services.AddSingleton<ICadenceEventStore, CadenceEventStore>();
builder.Services.AddHttpClient("cadence-reports", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<CadenceReporter>();
builder.Services.AddSingleton<ICadenceReporter>(sp => sp.GetRequiredService<CadenceReporter>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<CadenceReporter>());
builder.Services.AddSingleton<ICadenceOnboardingService, CadenceOnboardingService>();
// Members' interests, kept in CadenceE: read and saved while the member waits on
// the portal page, so a short timeout (the page then offers to try again).
builder.Services.AddHttpClient(MemberInterestsService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.MaxResponseContentBufferSize = MemberInterestsService.MaxReplyBytes;
});
builder.Services.AddSingleton<IMemberInterestsService, MemberInterestsService>();
// Meeting booking: settings, days and bookings; the invitation-token check and
// the site's own booking links; the emails; and the background queue that
// tells the CRM about each booking.
builder.Services.Configure<MeetingOptions>(builder.Configuration.GetSection("Meetings"));
builder.Services.AddSingleton<IMeetingStore, MeetingStore>();
builder.Services.AddSingleton<IMeetingInviteService, MeetingInviteService>();
builder.Services.AddSingleton<IMeetingLinkTokenService, MeetingLinkTokenService>();
builder.Services.AddSingleton<IMeetingEmailService, MeetingEmailService>();
builder.Services.AddHttpClient(MeetingCrmNotifier.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<MeetingCrmNotifier>();
builder.Services.AddSingleton<IMeetingCrmNotifier>(sp => sp.GetRequiredService<MeetingCrmNotifier>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<MeetingCrmNotifier>());
builder.Services.AddSingleton<IMeetingService, MeetingService>();
// Administrators' connections to Claude (AssistantController, AssistantGate).
builder.Services.AddSingleton<IAssistantConnectionStore, AssistantConnectionStore>();
// What Claude looks up (AssistantLookController).
builder.Services.AddSingleton<ClubReader>();
builder.Services.AddSingleton<LookNumbers>();
// Monitoring: the /health checks, the heartbeat of the meetings CRM sweep, the
// de-duplicated alert lines, and Application Insights when
// APPLICATIONINSIGHTS_CONNECTION_STRING is set (Monitoring/MonitoringSetup.cs).
builder.AddMonitoring();

builder.Services.AddControllers()
    .AddJsonOptions(opts =>
    {
        opts.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        opts.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// The API sits behind a reverse proxy in every non-dev environment (Azure App
// Service, App Gateway, Front Door). ForwardedHeadersMiddleware promotes the
// proxy-set X-Forwarded-For into HttpContext.Connection.RemoteIpAddress so
// rate limiting and audit logging see the real client IP — never the raw,
// caller-supplied header. KnownNetworks/KnownProxies are cleared: we trust
// exactly one hop (ForwardLimit = 1) — the last proxy in front of us — which
// is Azure's managed ingress. Direct callers can't spoof XFF.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.SetIsOriginAllowed(origin =>
              {
                  if (string.IsNullOrWhiteSpace(origin)) return false;
                  if (allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase)) return true;
                  if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
                  return uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                      || uri.Host.Equals("pavillon46.ch", StringComparison.OrdinalIgnoreCase)
                      || uri.Host.EndsWith(".pavillon46.ch", StringComparison.OrdinalIgnoreCase)
                      || uri.Host.EndsWith(".azurestaticapps.net", StringComparison.OrdinalIgnoreCase);
              })
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

// MUST run before anything that reads client IP or scheme.
app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseRouting();
// Right after routing, so that it knows the address, and before everything that answers.
app.UseMiddleware<AssistantGate>();
app.MapControllers();
app.MapHealth();

var sendgridOpts = app.Services.GetRequiredService<IOptions<SendGridOptions>>().Value;
if (!sendgridOpts.IsConfigured())
{
    app.Logger.LogWarning(
        "SendGrid is not fully configured (SENDGRID_API_KEY / FROM_EMAIL). Waitlist, credentials and password-reset emails will not be delivered.");
}
else
{
    app.Logger.LogInformation("SendGrid is configured (from {FromEmail}).", sendgridOpts.ResolvedFromEmail());
}

var cadenceOpts = app.Services.GetRequiredService<IOptions<CadenceOptions>>().Value;
if (!cadenceOpts.IsConfigured())
{
    app.Logger.LogWarning(
        "CADENCE_ONBOARDING_SECRET is not set (or shorter than {Min} characters). The CadenceE onboarding endpoint is off.",
        CadenceOptions.MinimumSecretLength);
}

var assistantOpts = app.Services.GetRequiredService<IOptions<AssistantOptions>>().Value;
if (!string.IsNullOrWhiteSpace(assistantOpts.HubUrl)
    && assistantOpts.BackUrl(app.Services.GetRequiredService<IOptions<AuthOptions>>().Value) is null)
{
    app.Logger.LogWarning(
        "ASSISTANT_HUB_URL is set, but nobody can connect Claude: it must be an https address without a path, and AUTH_TOKEN_SECRET a long random value of its own.");
}

await SeedInitialAdminAsync(app);

// Eagerly construct the unsubscribe token service so its configuration check
// (and the CRITICAL log when the secret is still a repo default) surfaces in the
// deploy logs at boot, rather than lying dormant until the first member clicks
// an unsubscribe link.
app.Services.GetRequiredService<IUnsubscribeTokenService>();
// Likewise for booking links: a missing secret shows at boot, not on the day the
// waitlist is put first for meetings.
app.Services.GetRequiredService<IMeetingLinkTokenService>();

app.Run();

// Inject kia@bonapp.group as an admin on startup if that mailbox is missing.
// Insert-only: never updates, deletes, or re-hashes an existing admin, and
// never writes members, applicants, activity, or reset tokens. A later deploy
// therefore cannot wipe production data or lock out a working desk.
static async Task SeedInitialAdminAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var sp = scope.ServiceProvider;
    var admins = sp.GetRequiredService<IAdminStore>();
    var auth = sp.GetRequiredService<IOptions<AuthOptions>>().Value;
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("AdminSeed");

    const string seedEmail = AuthOptions.DefaultAdminSeedEmail;

    try
    {
        var existing = await admins.ListAsync();
        var seed = existing.FirstOrDefault(a =>
            string.Equals((a.Email ?? "").Trim(), seedEmail, StringComparison.OrdinalIgnoreCase));
        if (seed is not null)
        {
            // Recovery when reset mail cannot be delivered: if Azure now has
            // ADMIN_SEED_PASSWORD and this account still must change password,
            // apply it. Never touch a desk that already chose its own password.
            var configured = auth.AdminSeedPassword ?? "";
            if (seed.MustChangePassword
                && !string.IsNullOrEmpty(configured)
                && !PasswordHasher.Verify(configured, seed.PasswordHash))
            {
                seed.PasswordHash = PasswordHasher.Hash(configured);
                seed.PasswordVersion = unchecked(seed.PasswordVersion + 1);
                seed.UpdatedAt = DateTime.UtcNow.ToString("o");
                await admins.UpsertAsync(seed);
                logger.LogInformation(
                    "Admin seed: applied ADMIN_SEED_PASSWORD for {Email} (must still change it on first login).",
                    seedEmail);
            }
            else
            {
                logger.LogInformation("Admin seed: {Email} already present — no admin rows changed.", seedEmail);
            }
            return;
        }

        // Deterministic id from the normalized email so that if several instances
        // cold-boot at once they converge on a single row, rather than creating
        // duplicate admins with different password hashes (which breaks login).
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("admin:" + seedEmail)))
            .ToLowerInvariant()[..32];

        if (existing.Any(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            logger.LogWarning("Admin seed: id for {Email} is already used — not overwriting that row.", seedEmail);
            return;
        }

        var generated = string.IsNullOrEmpty(auth.AdminSeedPassword);
        var password = generated ? PasswordHasher.GeneratePassword() : auth.AdminSeedPassword;
        var now = DateTime.UtcNow.ToString("o");

        await admins.UpsertAsync(new Admin
        {
            Id = id,
            Email = seedEmail,
            PasswordHash = PasswordHasher.Hash(password),
            FirstName = "Admin",
            Role = "admin",
            Status = "active",
            MustChangePassword = true,
            CreatedAt = now,
            UpdatedAt = now,
        });

        // Only ever write the cleartext temporary password to logs in Development.
        if (generated && app.Environment.IsDevelopment())
            logger.LogWarning(
                "Seeded initial admin {Email} with a generated temporary password (Development only): {Password} — change it on first login.",
                seedEmail, password);
        else if (generated)
            logger.LogInformation(
                "Seeded initial admin {Email}. Set a password with /admin/forgot-password — the generated secret was not logged.",
                seedEmail);
        else
            logger.LogInformation(
                "Seeded initial admin {Email} from configured seed password — change it on first login.",
                seedEmail);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Failed to seed the initial admin account.");
    }
}

static void MapLegacyEnvVars(IConfigurationManager config)
{
    void Map(string envName, string key)
    {
        var value = Environment.GetEnvironmentVariable(envName);
        if (!string.IsNullOrWhiteSpace(value)) config[key] = value;
    }

    Map("SENDGRID_API_KEY", "SendGrid:ApiKey");
    Map("FROM_EMAIL", "SendGrid:FromEmail");
    Map("SENDGRID_FROM_EMAIL", "SendGrid:FromEmail");
    Map("FROM_NAME", "SendGrid:FromName");
    Map("SENDGRID_FROM_NAME", "SendGrid:FromName");
    Map("ADMIN_EMAIL", "SendGrid:AdminEmail");

    Map("TWILIO_ACCOUNT_SID", "Twilio:AccountSid");
    Map("TWILIO_AUTH_TOKEN", "Twilio:AuthToken");
    Map("TWILIO_VERIFY_SERVICE_SID", "Twilio:VerifyServiceSid");

    Map("LEADS_WEBHOOK_URL", "LeadsWebhook:Url");
    Map("LEADS_WEBHOOK_API_KEY", "LeadsWebhook:ApiKey");

    var activityEnabled = Environment.GetEnvironmentVariable("ACTIVITY_LOG_ENABLED");
    if (!string.IsNullOrEmpty(activityEnabled))
    {
        config["Activity:Enabled"] = (!string.Equals(activityEnabled, "false", StringComparison.OrdinalIgnoreCase)).ToString();
    }
    Map("ACTIVITY_REPORT_KEY", "Activity:ReportKey");
    Map("ACTIVITY_IP_SALT", "Activity:IpSalt");
    Map("ACTIVITY_DAILY_REPORT_TO", "Activity:DailyReportTo");
    Map("ACTIVITY_REPORT_FILE_PATH", "Activity:FilePath");
    var maxLimit = Environment.GetEnvironmentVariable("ACTIVITY_REPORT_MAX_LIMIT");
    if (int.TryParse(maxLimit, out var lim)) config["Activity:MaxReportLimit"] = lim.ToString();
    var maxScan = Environment.GetEnvironmentVariable("ACTIVITY_REPORT_MAX_SCAN");
    if (int.TryParse(maxScan, out var scan)) config["Activity:MaxScan"] = scan.ToString();

    Map("AZURE_STORAGE_CONNECTION_STRING", "AzureStorage:ConnectionString");
    Map("AZURE_STORAGE_TABLE_NAME", "AzureStorage:TableName");
    Map("AZURE_STORAGE_MEMBERS_TABLE", "AzureStorage:MembersTableName");
    Map("AZURE_STORAGE_APPLICANTS_TABLE", "AzureStorage:ApplicantsTableName");
    Map("AZURE_STORAGE_ADMINS_TABLE", "AzureStorage:AdminsTableName");
    Map("AZURE_STORAGE_RESET_TOKENS_TABLE", "AzureStorage:PasswordResetTokensTableName");
    Map("AZURE_STORAGE_NEWSLETTERS_TABLE", "AzureStorage:NewslettersTableName");

    // Newsletter module — HMAC secret for stateless unsubscribe tokens, the
    // Anthropic credentials for the AI drafter, the Unsplash key for cover
    // lookup, and the SendGrid batch cap.
    Map("NEWSLETTER_UNSUBSCRIBE_SECRET", "Newsletter:UnsubscribeSecret");
    Map("ANTHROPIC_API_KEY", "Newsletter:AnthropicApiKey");
    Map("ANTHROPIC_MODEL", "Newsletter:AnthropicModel");
    Map("UNSPLASH_ACCESS_KEY", "Newsletter:UnsplashAccessKey");
    var newsletterBatch = Environment.GetEnvironmentVariable("NEWSLETTER_BATCH_SIZE");
    if (int.TryParse(newsletterBatch, out var batchSize) && batchSize > 0)
        config["Newsletter:MaxRecipientsPerBatch"] = batchSize.ToString();

    Map("SITE_URL", "Site:Url");
    Map("NEXT_PUBLIC_SITE_URL", "Site:Url");

    // Member auth + admin member management.
    Map("AUTH_TOKEN_SECRET", "Auth:TokenSecret");
    Map("AUTH_ADMIN_KEY", "Auth:AdminKey");
    Map("AUTH_FILE_PATH", "Auth:FilePath");
    Map("ADMIN_SEED_PASSWORD", "Auth:AdminSeedPassword");
    var ttl = Environment.GetEnvironmentVariable("AUTH_TOKEN_TTL_HOURS");
    if (int.TryParse(ttl, out var ttlHours)) config["Auth:TokenTtlHours"] = ttlHours.ToString();
    var bonus = Environment.GetEnvironmentVariable("REFERRAL_BONUS_POINTS");
    if (int.TryParse(bonus, out var bonusPoints)) config["Auth:ReferralBonusPoints"] = bonusPoints.ToString();
    var resetTtl = Environment.GetEnvironmentVariable("PASSWORD_RESET_TTL_MINUTES");
    if (int.TryParse(resetTtl, out var resetTtlMinutes)) config["Auth:PasswordResetTtlMinutes"] = resetTtlMinutes.ToString();

    // CadenceE CRM onboarding handoff (CadenceIntegrationController).
    Map("CADENCE_ONBOARDING_SECRET", "Cadence:OnboardingSecret");
    var cadenceTolerance = Environment.GetEnvironmentVariable("CADENCE_SIGNATURE_TOLERANCE_SECONDS");
    if (int.TryParse(cadenceTolerance, out var toleranceSeconds)) config["Cadence:SignatureToleranceSeconds"] = toleranceSeconds.ToString();
    var welcomeTtl = Environment.GetEnvironmentVariable("CADENCE_WELCOME_LINK_TTL_HOURS");
    if (int.TryParse(welcomeTtl, out var welcomeTtlHours)) config["Cadence:WelcomeLinkTtlHours"] = welcomeTtlHours.ToString();
    Map("AZURE_STORAGE_CADENCE_EVENTS_TABLE", "AzureStorage:CadenceEventsTableName");

    // Meeting booking (MeetingsController, AdminMeetingsController).
    Map("MEETINGS_NOTIFY_EMAILS", "Meetings:NotifyEmails");
    Map("MEETINGS_LINK_SECRET", "Meetings:LinkSecret");
    Map("CADENCE_ORGANIZATION_ID", "Cadence:OrganizationId");
    Map("CADENCE_CRM_URL", "Cadence:CrmUrl");
    Map("AZURE_STORAGE_MEETINGS_TABLE", "AzureStorage:MeetingsTableName");

    // Connecting Claude (AssistantController). Only "true" allows changes, and a
    // typing mistake must not stop the site from starting.
    Map("ASSISTANT_HUB_URL", "Assistant:HubUrl");
    var assistantChanges = (Environment.GetEnvironmentVariable("ASSISTANT_CHANGES") ?? "").Trim();
    config["Assistant:Changes"] = string.Equals(assistantChanges, "true", StringComparison.OrdinalIgnoreCase).ToString();

    // Monitoring (Monitoring/MonitoringSetup.cs). Unset: Application Insights is off.
    Map("APPLICATIONINSIGHTS_CONNECTION_STRING", "ApplicationInsights:ConnectionString");
}
