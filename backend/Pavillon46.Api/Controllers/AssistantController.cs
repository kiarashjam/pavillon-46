using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

/// <summary>
/// The door for Claude (backend/README.md, Claude). An administrator connects their own Claude on
/// the console's page, signed in as always; the server that connects Claude then exchanges the
/// one-time code for a key, and the key for sessions of ten minutes. What those sessions reach is
/// decided by <see cref="AssistantGate"/>. Addresses, fields, errorTypes and lifetimes are shared
/// with the company's other systems: change them only together.
/// </summary>
[ApiController]
[Route("api/assistant")]
public class AssistantController : ControllerBase
{
    private readonly IAssistantConnectionStore _connections;
    private readonly IAdminStore _admins;
    private readonly ITokenService _tokens;
    private readonly KeyedRateLimiter _limiter;
    private readonly AssistantOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<AssistantController> _logger;
    // Null while the door is closed.
    private readonly string? _backUrl;

    public AssistantController(
        IAssistantConnectionStore connections,
        IAdminStore admins,
        ITokenService tokens,
        KeyedRateLimiter limiter,
        IOptions<AssistantOptions> options,
        IOptions<AuthOptions> auth,
        TimeProvider clock,
        ILogger<AssistantController> logger)
    {
        _connections = connections;
        _admins = admins;
        _tokens = tokens;
        _limiter = limiter;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
        _backUrl = _options.BackUrl(auth.Value);
    }

    [HttpGet("")]
    [AdminAuthorize]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (_backUrl is null) return Refuse(AssistantRefusal.NotOpen);
        var session = HttpContext.GetAdmin()!;
        var admin = await _admins.GetByIdAsync(session.MemberId, ct);
        if (admin is null) return Unauthorized(new { message = "Unauthorized" });

        var connections = await _connections.ListOpenAsync(admin, ct);
        return Ok(new
        {
            open = true,
            changes = _options.Changes,
            cancelTo = _backUrl,
            signInAgain = SignedInLongAgo(session),
            account = new { email = admin.Email, name = MeetingService.HostName(admin) },
            connections = connections.Select(c => new { access = c.Access, since = c.CreatedAt, lastUsed = c.LastUsedAt, until = c.Until }),
        });
    }

    [HttpPost("allow")]
    [AdminAuthorize]
    public async Task<IActionResult> Allow([FromBody] AssistantAllowRequest? body, CancellationToken ct)
    {
        if (_backUrl is null) return Refuse(AssistantRefusal.NotOpen);
        if (!IsChallenge(body?.Challenge) || !IsAccess(body?.Access)) return Refuse(AssistantRefusal.Invalid);
        var session = HttpContext.GetAdmin()!;
        var admin = await _admins.GetByIdAsync(session.MemberId, ct);
        if (admin is null) return Unauthorized(new { message = "Unauthorized" });
        if (admin.MustChangePassword) return Refuse(AssistantRefusal.AccountNotReady);
        if (body!.Access == AssistantConnection.Change && !_options.Changes) return Refuse(AssistantRefusal.ChangesOff);
        if (SignedInLongAgo(session)) return Refuse(AssistantRefusal.SignInAgain);

        var code = await _connections.AllowAsync(session, body.Access!, body.Challenge!, ct);
        _logger.LogInformation("assistant.allowed admin={Admin} access={Access}", admin.Id, body.Access);
        return Ok(new { continueTo = QueryHelpers.AddQueryString(_backUrl, "code", code) });
    }

    [HttpDelete("")]
    [AdminAuthorize]
    public async Task<IActionResult> Disconnect()
    {
        if (_backUrl is null) return Refuse(AssistantRefusal.NotOpen);
        var adminId = HttpContext.GetAdmin()!.MemberId;
        await _connections.EndAllAsync(adminId);
        _logger.LogInformation("assistant.disconnected admin={Admin}", adminId);
        return Ok(new { ok = true });
    }

    [HttpPost("connect")]
    public async Task<IActionResult> Connect([FromBody] AssistantConnectRequest? body, CancellationToken ct)
    {
        if (_backUrl is null) return Refuse(AssistantRefusal.NotOpen);
        if (IsRateLimited()) return TooMany();

        var made = await _connections.ConnectAsync(body?.Code ?? "", body?.Verifier ?? "", ct);
        if (made is null) return Refuse(AssistantRefusal.Invalid);
        var (connection, key) = made.Value;
        // A new password or a closed account since "Allow".
        var admin = await _admins.GetByIdAsync(connection.AdminId, ct);
        if (admin is null || !connection.StillBelongsTo(admin)) return Refuse(AssistantRefusal.Invalid);

        _logger.LogInformation("assistant.connected admin={Admin} connection={Connection} access={Access}", admin.Id, connection.Id, connection.Access);
        return Ok(new
        {
            key,
            access = connection.Access,
            account = new { id = admin.Id, email = admin.Email, name = MeetingService.HostName(admin) },
        });
    }

    [HttpPost("session")]
    public async Task<IActionResult> Session([FromBody] AssistantSessionRequest? body, CancellationToken ct)
    {
        if (_backUrl is null) return Refuse(AssistantRefusal.NotOpen);
        if (IsRateLimited()) return TooMany();
        if (!IsAccess(body?.Access)) return Refuse(AssistantRefusal.Invalid);

        var connection = await _connections.FindByKeyAsync(body!.Key ?? "", ct);
        var admin = connection is null ? null : await _admins.GetByIdAsync(connection.AdminId, ct);
        if (connection is null || admin is null || !connection.StillBelongsTo(admin)) return Refuse(AssistantRefusal.ConnectionEnded);
        if (admin.MustChangePassword) return Refuse(AssistantRefusal.AccountNotReady);
        if (body.Access == AssistantConnection.Change && !(_options.Changes && connection.Access == AssistantConnection.Change))
            return Refuse(AssistantRefusal.ChangesOff);
        if (!await _connections.MarkUsedAsync(connection.Id, ct)) return Refuse(AssistantRefusal.ConnectionEnded);

        var (token, expiresAt) = _tokens.CreateForAssistant(admin, connection, body.Access!);
        return Ok(new { token, expiresAt });
    }

    // A session copied out of a browser must not become a connection of ninety days.
    private bool SignedInLongAgo(MemberPrincipal session) => _clock.GetUtcNow() - session.IssuedAt > TimeSpan.FromMinutes(10);

    // Far above what one server needs for a whole team: a code or a key cannot be guessed, but a
    // stranger could keep the store busy.
    private bool IsRateLimited() =>
        _limiter.IsRateLimited("assistant", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", 60, 60_000);

    private ObjectResult TooMany() =>
        StatusCode(429, new { message = "Too many requests. Please try again later.", errorType = "rate_limited" });

    private ObjectResult Refuse(AssistantRefusal refusal) =>
        StatusCode(refusal.Status, new { message = refusal.Message, errorType = refusal.ErrorType });

    private static bool IsAccess(string? value) => value is AssistantConnection.Read or AssistantConnection.Change;

    /// <summary>A SHA-256 in base64url.</summary>
    private static bool IsChallenge(string? value) =>
        value is { Length: 43 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
