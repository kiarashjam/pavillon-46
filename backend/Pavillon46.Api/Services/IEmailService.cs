using Pavillon46.Api.Models;

namespace Pavillon46.Api.Services;

public interface IEmailService
{
    bool IsConfigured { get; }
    /// <summary>
    /// The team's notification and the applicant's confirmation. With <paramref name="bookingUrl"/>
    /// (the waitlist comes first for meetings), the confirmation offers to choose a time.
    /// </summary>
    Task SendWaitlistEmailsAsync(WaitlistSubmitRequest request, string lang, string? bookingUrl = null, CancellationToken ct = default);
    Task SendRawEmailAsync(string toEmail, string subject, string plainText, string html, CancellationToken ct = default);
    Task SendMemberCredentialsAsync(Member member, string plainPassword, string lang, CancellationToken ct = default);
    Task SendPasswordChangedAsync(Member member, string lang, CancellationToken ct = default);
    Task SendPasswordResetEmailAsync(Member member, string resetUrl, DateTime expiresAtUtc, int ttlMinutes, string lang, CancellationToken ct = default);
    Task SendAdminPasswordResetEmailAsync(Admin admin, string resetUrl, DateTime expiresAtUtc, int ttlMinutes, CancellationToken ct = default);
    Task SendAdminPasswordChangedAsync(Admin admin, CancellationToken ct = default);
    Task SendAdminCredentialsAsync(Admin admin, string plainPassword, CancellationToken ct = default);
    Task<CadenceSender> SendCadenceWelcomeAsync(Member member, CadenceWelcome welcome, CancellationToken ct = default);

    /// <summary>
    /// Tells someone a member referred them, in <paramref name="lang"/>: informative only, no
    /// button and no link. Throws when SendGrid is not configured or refuses it.
    /// </summary>
    Task SendReferralNoticeAsync(string toEmail, string firstName, string referrerName, string lang, CancellationToken ct = default);

    /// <summary>Who email goes out from by default: FROM_NAME and FROM_EMAIL.</summary>
    (string Name, string Email) DefaultSender { get; }
}
