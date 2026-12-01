using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;

namespace Pavillon46.Api.Services;

public interface IMeetingLinkTokenService
{
    /// <summary>
    /// False when links can be neither signed nor accepted: outside Development,
    /// with no secret of its own and a session secret that is a repo default.
    /// </summary>
    bool IsAvailable { get; }

    /// <summary>A booking link token for this person, valid <see cref="MeetingLinkTokenService.Lifetime"/>; null when not available.</summary>
    string? Create(string email, string firstName, string lastName);

    /// <summary>The person a token was made for; null when it is malformed, forged, expired, or links are not available.</summary>
    MeetingBookingLink? Verify(string? token);
}

/// <summary>
/// The personal booking link this site emails a waitlist applicant or a member,
/// so they can book while "Ask people to join the waitlist before they book" is
/// on: <c>/rendez-vous?link={token}</c>, the token being
/// <c>base64url(utf8 JSON) "." base64url(HMAC-SHA256(secret, ascii("p46-meeting-link:v1." + first part)))</c>
/// and the payload <c>{ v: 1, e, f, l, x }</c> — email, first name, last name,
/// expiry in Unix seconds. The same shape as a CadenceE invitation, so the page
/// treats both alike; the purpose prefix keeps it from ever passing for one,
/// for a session token or for an unsubscribe link, even under a shared secret.
/// </summary>
/// <remarks>
/// Secret: <c>MEETINGS_LINK_SECRET</c>, else <c>AUTH_TOKEN_SECRET</c>, as
/// <see cref="UnsubscribeTokenService"/> falls back. A secret that is empty, a
/// default committed to this repository or shorter than 32 characters is public
/// knowledge: outside Development the service then signs nothing and accepts
/// nothing (anyone reading the source could otherwise book in anyone's name
/// past the waitlist), and logs CRITICAL at startup. Stateless: a link stays
/// valid until it expires, however often it is used.
/// </remarks>
public sealed partial class MeetingLinkTokenService : IMeetingLinkTokenService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    public const int MinimumSecretLength = 32;

    private const string Purpose = "p46-meeting-link:v1.";
    private const int MaxTokenLength = 2048;

    // The compile-time defaults, read off fresh option instances so this check
    // tracks Options.cs instead of copying the literals.
    private static readonly string DefaultTokenSecret = new AuthOptions().TokenSecret;
    private static readonly string DefaultUnsubscribeSecret = new NewsletterOptions().UnsubscribeSecret;

    private readonly byte[] _key;
    private readonly bool _available;

    public MeetingLinkTokenService(
        IOptions<MeetingOptions> meetings,
        IOptions<AuthOptions> auth,
        IHostEnvironment environment,
        ILogger<MeetingLinkTokenService> logger)
    {
        var secret = (meetings.Value.LinkSecret ?? "").Trim();
        if (secret.Length == 0) secret = (auth.Value.TokenSecret ?? "").Trim();
        _key = Encoding.UTF8.GetBytes(secret);

        var isPublic = secret.Length < MinimumSecretLength
            || string.Equals(secret, DefaultTokenSecret, StringComparison.Ordinal)
            || string.Equals(secret, DefaultUnsubscribeSecret, StringComparison.Ordinal);
        _available = !isPublic || environment.IsDevelopment();

        if (!_available)
        {
            logger.LogCritical(
                "MEETINGS_LINK_SECRET is not set and AUTH_TOKEN_SECRET is a repo default (or shorter than {Min} characters). "
                + "Booking links are off: while the meeting settings ask people to join the waitlist first, only CadenceE "
                + "invitations can book. Generate a secret with: openssl rand -base64 48",
                MinimumSecretLength);
        }
        else if (isPublic)
        {
            logger.LogWarning("Booking links are signed with a development secret. Set MEETINGS_LINK_SECRET before deploying.");
        }
    }

    public bool IsAvailable => _available;

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex Base64UrlPart();

    public string? Create(string email, string firstName, string lastName)
    {
        if (!_available || !MeetingRules.IsEmail(email)) return null;
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            v = 1,
            e = email.Trim(),
            f = MeetingRules.OneLine(firstName),
            l = MeetingRules.OneLine(lastName),
            x = DateTimeOffset.UtcNow.Add(Lifetime).ToUnixTimeSeconds(),
        });
        var first = Base64Url(payload);
        return $"{first}.{Base64Url(Mac(first))}";
    }

    public MeetingBookingLink? Verify(string? token)
    {
        if (!_available) return null;
        var raw = (token ?? "").Trim();
        if (raw.Length is 0 or > MaxTokenLength) return null;
        var parts = raw.Split('.');
        if (parts.Length != 2 || !Base64UrlPart().IsMatch(parts[0]) || !Base64UrlPart().IsMatch(parts[1])) return null;

        var given = FromBase64Url(parts[1]);
        if (given is null || !CryptographicOperations.FixedTimeEquals(Mac(parts[0]), given)) return null;

        var payload = FromBase64Url(parts[0]);
        if (payload is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("v", out var v) || !v.TryGetInt32(out var version) || version != 1) return null;
            if (!root.TryGetProperty("x", out var x) || !x.TryGetInt64(out var expiry)) return null;
            if (expiry <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
            var email = Text(root, "e", MeetingRules.MaxEmailLength);
            if (!MeetingRules.IsEmail(email)) return null;
            return new MeetingBookingLink(
                email,
                Text(root, "f", MeetingRules.MaxNameLength),
                Text(root, "l", MeetingRules.MaxNameLength),
                DateTimeOffset.FromUnixTimeSeconds(Math.Min(expiry, DateTimeOffset.MaxValue.ToUnixTimeSeconds())));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>The booking page in this language, relative to the site: "rendez-vous" or "en/meeting".</summary>
    public static string PagePath(string? lang) => lang == "en" ? "en/meeting" : "rendez-vous";

    private byte[] Mac(string firstPart) => HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(Purpose + firstPart));

    private static string Text(JsonElement root, string name, int max)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String) return "";
        var value = MeetingRules.OneLine(el.GetString());
        return value.Length > max ? value[..max].Trim() : value;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? FromBase64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        s = (s.Length % 4) switch { 2 => s + "==", 3 => s + "=", 0 => s, _ => "" };
        if (s.Length == 0) return null;
        var buffer = new byte[s.Length * 3 / 4];
        return Convert.TryFromBase64String(s, buffer, out var written) ? buffer[..written] : null;
    }
}
