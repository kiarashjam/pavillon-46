namespace Pavillon46.Api.Models;

/// <summary>
/// One administrator's connection to Claude. "Allow" makes it with a one-time code, and the code
/// turns it into a connection with a key. Of both only a hash is kept.
/// </summary>
public class AssistantConnection
{
    public const string Read = "read";
    public const string Change = "change";

    /// <summary>
    /// The role of a session made from a connection (TokenService). Neither "admin" nor "member",
    /// so that it opens nothing where AssistantGate did not let it through.
    /// </summary>
    public const string SessionRole = "assistant";

    public string Id { get; set; } = "";
    public string AdminId { get; set; } = "";
    public string Access { get; set; } = Read;
    // Of the session that pressed "Allow" (Admin.PasswordVersion): a new password ends the connection.
    public int PasswordVersion { get; set; }
    // Both empty once the code is used.
    public string CodeHash { get; set; } = "";
    public string Challenge { get; set; } = "";
    public string KeyHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    // Two minutes for the code, then ninety days for the connection.
    public DateTimeOffset Until { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    // The stamp for conditional writes on the file and memory fallbacks, as on Newsletter.
    public string RowVersion { get; set; } = "";

    public bool IsOpen(DateTimeOffset now) => EndedAt is null && KeyHash.Length > 0 && now < Until;

    /// <summary>The account may still sign in, with the password it had when it pressed "Allow".</summary>
    public bool StillBelongsTo(Admin admin) => admin.IsActive() && admin.PasswordVersion == PasswordVersion;
}

public class AssistantAllowRequest
{
    public string? Challenge { get; set; }
    public string? Access { get; set; }
}

public class AssistantConnectRequest
{
    public string? Code { get; set; }
    public string? Verifier { get; set; }
}

public class AssistantSessionRequest
{
    public string? Key { get; set; }
    public string? Access { get; set; }
}

/// <summary>
/// Every way the door says no. The server that connects Claude acts on <see cref="ErrorType"/>,
/// which it shares with the company's other systems, and never on the message.
/// </summary>
public record AssistantRefusal(int Status, string ErrorType, string Message)
{
    public static readonly AssistantRefusal NotOpen = new(403, "not_open", "Claude is not switched on for this console.");
    public static readonly AssistantRefusal Invalid = new(400, "invalid", "This link is not valid any more. Start again from Claude.");
    // The same for an unknown, ended or old key, a new password and a closed account, so that a
    // stolen key learns nothing.
    public static readonly AssistantRefusal ConnectionEnded = new(401, "connection_ended", "This connection has ended.");
    public static readonly AssistantRefusal AccountNotReady = new(403, "account_not_ready", "Choose a new password in the admin console first.");
    public static readonly AssistantRefusal ChangesOff = new(403, "changes_off", "Claude can only look things up here.");
    public static readonly AssistantRefusal SignInAgain = new(403, "sign_in_again", "Sign in again first.");
    public static readonly AssistantRefusal NotForAssistant = new(403, "not_for_assistant", "Claude cannot use this address.");
}
