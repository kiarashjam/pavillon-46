using Microsoft.Extensions.DependencyInjection;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>Takes every email the site writes, instead of SendGrid.</summary>
public sealed class Mailbox : IEmailService
{
    public List<(string To, string Subject, string Text)> Mails { get; } = new();

    public Action<IServiceCollection> Instead => services => services.AddSingleton<IEmailService>(this);

    public bool IsConfigured => true;
    public (string Name, string Email) DefaultSender => ("Pavillon 46", "club@example.com");

    private Task Take(string to, string subject, string text = "")
    {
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
