using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Security;

/// <summary>
/// The one check for every request that carries a session for Claude (AssistantController). It runs
/// after routing and before anything that answers, so nothing is reached around it. It can only
/// take away: [AdminAuthorize] still checks the account behind the session. Every other request
/// passes untouched.
/// </summary>
public class AssistantGate
{
    public const string ItemsKey = "AssistantPrincipal";

    private readonly RequestDelegate _next;
    private readonly ITokenService _tokens;
    private readonly IAssistantConnectionStore _connections;
    private readonly AssistantOptions _options;
    private readonly AuthOptions _auth;
    private readonly ILogger<AssistantGate> _logger;

    public AssistantGate(
        RequestDelegate next,
        ITokenService tokens,
        IAssistantConnectionStore connections,
        IOptions<AssistantOptions> options,
        IOptions<AuthOptions> auth,
        ILogger<AssistantGate> logger)
    {
        _next = next;
        _tokens = tokens;
        _connections = connections;
        _options = options.Value;
        _auth = auth.Value;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        var session = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? _tokens.Validate(header["Bearer ".Length..].Trim())
            : null;
        if (session is null || !session.IsAssistant)
        {
            await _next(context);
            return;
        }

        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var address = $"{context.Request.Method} /{route?.TrimStart('/')}";
        var changes = AssistantAddresses.Changing.Contains(address);

        if (await RefusalAsync(session, address, changes, context.RequestAborted) is { } refusal)
        {
            context.Response.StatusCode = refusal.Status;
            await context.Response.WriteAsJsonAsync(new { message = refusal.Message, errorType = refusal.ErrorType });
            return;
        }

        // The addresses' own log lines name the administrator, but not that it was through Claude.
        if (changes)
            _logger.LogInformation("assistant.change address={Address} admin={Admin} connection={Connection}", address, session.MemberId, session.ConnectionId);

        session.Role = "admin";
        context.Items[ItemsKey] = session;
        await _next(context);
    }

    private async Task<AssistantRefusal?> RefusalAsync(MemberPrincipal session, string address, bool changes, CancellationToken ct)
    {
        if (_options.BackUrl(_auth) is null) return AssistantRefusal.NotOpen;
        if (!changes && !AssistantAddresses.Reading.Contains(address)) return AssistantRefusal.NotForAssistant;
        if (changes && session.Access != AssistantConnection.Change) return AssistantRefusal.NotForAssistant;
        if (changes && !_options.Changes) return AssistantRefusal.ChangesOff;
        // Throws when the store does not answer, and the request ends there.
        return await _connections.IsOpenAsync(session.ConnectionId, ct) ? null : AssistantRefusal.ConnectionEnded;
    }
}

public static class AssistantHttpContextExtensions
{
    /// <summary>The administrator behind a session for Claude, once AssistantGate let it through.</summary>
    public static MemberPrincipal? GetAssistant(this HttpContext context) =>
        context.Items[AssistantGate.ItemsKey] as MemberPrincipal;
}
