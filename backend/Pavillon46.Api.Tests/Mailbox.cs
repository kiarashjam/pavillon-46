using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;
using SendGrid;

namespace Pavillon46.Api.Tests;

/// <summary>Takes every email the site writes, instead of SendGrid.</summary>
public sealed class Mailbox : IEmailService
{
    public List<(string To, string Subject, string Text)> Mails { get; } = new();

    public Action<IServiceCollection> Instead => services => services.AddSingleton<IEmailService>(this);

    public bool IsConfigured { get; set; } = true;
    /// <summary>The mail service takes nothing.</summary>
    public bool Fails { get; set; }
    public (string Name, string Email) DefaultSender => ("Pavillon 46", "club@example.com");

    private Task Take(string to, string subject, string text = "")
    {
        if (Fails) throw new HttpRequestException("refused");
        lock (Mails) Mails.Add((to, subject, text));
        return Task.CompletedTask;
    }

    public Task SendRawEmailAsync(string toEmail, string subject, string plainText, string html, CancellationToken ct = default) => Take(toEmail, subject, plainText);
    public Task SendReferralNoticeAsync(string toEmail, string firstName, string referrerName, string lang, CancellationToken ct = default) => Take(toEmail, "referral notice");
    public Task SendWaitlistEmailsAsync(WaitlistSubmitRequest request, string lang, string? bookingUrl = null, CancellationToken ct = default) => Take("team", "waitlist");
    public Task SendMemberCredentialsAsync(Member member, string plainPassword, string lang, CancellationToken ct = default) => Take(member.Email, "credentials");
    public Task SendPasswordChangedAsync(Member member, string lang, CancellationToken ct = default) => Take(member.Email, "password changed");
    public Task SendPasswordResetEmailAsync(Member member, string resetUrl, DateTime expiresAtUtc, int ttlMinutes, string lang, CancellationToken ct = default) => Take(member.Email, "password reset");
    public Task SendAdminPasswordResetEmailAsync(Admin admin, string resetUrl, DateTime expiresAtUtc, int ttlMinutes, CancellationToken ct = default) => Take(admin.Email, "password reset");
    public Task SendAdminPasswordChangedAsync(Admin admin, CancellationToken ct = default) => Take(admin.Email, "password changed");
    public Task SendAdminCredentialsAsync(Admin admin, string plainPassword, CancellationToken ct = default) => Take(admin.Email, "credentials");
    public async Task<CadenceSender> SendCadenceWelcomeAsync(Member member, CadenceWelcome welcome, CancellationToken ct = default)
    {
        await Take(member.Email, "welcome");
        return new CadenceSender("Pavillon 46", "club@example.com", null, null);
    }
}

/// <summary>Takes the newsletters as the site hands them to SendGrid: who gets which words.</summary>
public sealed class Outbox : HttpMessageHandler
{
    public List<(string[] To, string Subject, string Text)> Mails { get; } = new();
    public HttpStatusCode Answer { get; set; } = HttpStatusCode.Accepted;

    public Action<IServiceCollection> Instead => services =>
    {
        services.PostConfigure<SendGridOptions>(o => (o.ApiKey, o.FromEmail) = ("invented", "club@example.com"));
        services.PostConfigure<NewsletterOptions>(o => (o.RetryDelayMs, o.UnsubscribeSecret) = (0, "a-long-secret-that-only-these-tests-use"));
        services.AddSingleton<INewsletterSender>(sp => new NewsletterSender(
            sp.GetRequiredService<IMemberStore>(), sp.GetRequiredService<INewsletterStore>(), sp.GetRequiredService<IUnsubscribeTokenService>(),
            sp.GetRequiredService<IOptions<SendGridOptions>>(), sp.GetRequiredService<IOptions<SiteOptions>>(), sp.GetRequiredService<IOptions<NewsletterOptions>>(),
            sp.GetRequiredService<INewsletterEmailRenderer>(), sp.GetRequiredService<ILogger<NewsletterSender>>())
        {
            Connect = key => new SendGridClient(new HttpClient(this, disposeHandler: false), key),
        });
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var mail = JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(ct));
        var people = mail.GetProperty("personalizations").EnumerateArray().ToList();
        Mails.Add((people.SelectMany(p => p.GetProperty("to").EnumerateArray()).Select(to => to.GetProperty("email").GetString()!).ToArray(),
            people[0].GetProperty("substitutions").GetProperty("%%P46_SUBJECT%%").GetString()!, mail.GetProperty("content")[0].GetProperty("value").GetString()!));
        return new HttpResponseMessage(Answer) { Content = new StringContent("SECRET words of the mail service") };
    }
}

/// <summary>Takes the leads that the site sends to the CRM.</summary>
public sealed class Leads : ILeadsWebhookService
{
    public List<LeadPayload> Sent { get; } = new();
    /// <summary>The CRM does not answer.</summary>
    public bool Fails { get; set; }

    public Task<WebhookResult> PostLeadAsync(LeadPayload lead, CancellationToken ct = default)
    {
        if (Fails) throw new HttpRequestException("refused");
        lock (Sent) Sent.Add(lead);
        return Task.FromResult(new WebhookResult { Ok = true, Attempted = true });
    }
}
