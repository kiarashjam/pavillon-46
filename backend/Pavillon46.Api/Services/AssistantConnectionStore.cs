using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;

namespace Pavillon46.Api.Services;

public interface IAssistantConnectionStore
{
    /// <summary>Notes that the administrator behind this session allowed a connection. Returns the one-time code for it.</summary>
    Task<string> AllowAsync(MemberPrincipal session, string access, string challenge, CancellationToken ct = default);

    /// <summary>
    /// Uses a code: the connection and its key. Null when the code is unknown, used or older than
    /// two minutes, or when the verifier is not the one its challenge was made from.
    /// </summary>
    Task<(AssistantConnection Connection, string Key)?> ConnectAsync(string code, string verifier, CancellationToken ct = default);

    /// <summary>The open connection with this key.</summary>
    Task<AssistantConnection?> FindByKeyAsync(string key, CancellationToken ct = default);

    /// <summary>Notes, to the minute, that the connection was used. False when it is no longer open.</summary>
    Task<bool> MarkUsedAsync(string id, CancellationToken ct = default);

    /// <summary>Throws when the store does not answer: a connection nobody can check is not open.</summary>
    Task<bool> IsOpenAsync(string id, CancellationToken ct = default);

    /// <summary>The connections this account can end, newest first.</summary>
    Task<List<AssistantConnection>> ListOpenAsync(Admin admin, CancellationToken ct = default);

    /// <summary>
    /// Ends every connection of an account for good, and every code not used yet. Always to the
    /// end, also when the browser that asked for it is gone.
    /// </summary>
    Task EndAllAsync(string adminId);
}

/// <summary>
/// Persists <see cref="AssistantConnection"/> rows with the same Azure Table → JSONL file → memory
/// fallback as the other stores. A few rows per administrator, so a scan by hash is fine.
/// </summary>
public class AssistantConnectionStore : IAssistantConnectionStore
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ConnectionLifetime = TimeSpan.FromDays(90);

    private const int MaxAttempts = 5;

    private readonly InnerStore _inner;
    private readonly TimeProvider _clock;
    private readonly byte[] _secret;

    public AssistantConnectionStore(
        IOptions<AzureStorageOptions> storage,
        IOptions<AuthOptions> auth,
        TimeProvider clock,
        ILogger<AssistantConnectionStore> logger)
    {
        _clock = clock;
        _secret = Encoding.UTF8.GetBytes(auth.Value.TokenSecret);
        _inner = new InnerStore(
            storage.Value.ConnectionString,
            storage.Value.AssistantConnectionsTableName,
            auth.Value.FilePath is { Length: > 0 } p ? Path.Combine(Path.GetDirectoryName(p) ?? "", "assistant_connections.jsonl") : "",
            auth.Value.DisableFileStorage,
            logger);
    }

    public async Task<string> AllowAsync(MemberPrincipal session, string access, string challenge, CancellationToken ct = default)
    {
        var code = ResetTokenGenerator.GenerateRaw();
        var now = _clock.GetUtcNow();
        await _inner.UpsertAsync(new AssistantConnection
        {
            Id = Guid.NewGuid().ToString("N"),
            AdminId = session.MemberId,
            Access = access,
            PasswordVersion = session.PasswordVersion,
            CodeHash = ResetTokenGenerator.Hash(code),
            Challenge = challenge,
            CreatedAt = now,
            Until = now + CodeLifetime,
        }, ct);
        return code;
    }

    public async Task<(AssistantConnection Connection, string Key)?> ConnectAsync(string code, string verifier, CancellationToken ct = default)
    {
        var codeHash = ResetTokenGenerator.Hash(code);
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(verifier)));
        var found = (await _inner.ListAsync(ct)).FirstOrDefault(c => ResetTokenGenerator.HashesEqual(c.CodeHash, codeHash));
        if (found is null) return null;

        var key = ResetTokenGenerator.GenerateRaw();
        var now = _clock.GetUtcNow();
        var connection = await ChangeAsync(found.Id, c =>
        {
            // Checked on the very row that is written: of two calls with the same code, the
            // second finds it used.
            if (!ResetTokenGenerator.HashesEqual(c.CodeHash, codeHash)
                || !ResetTokenGenerator.HashesEqual(c.Challenge, challenge)
                || c.EndedAt is not null
                || now >= c.Until) return false;
            c.CodeHash = "";
            c.Challenge = "";
            c.KeyHash = HashKey(key);
            c.Until = now + ConnectionLifetime;
            return true;
        }, ct);
        return connection is null ? null : (connection, key);
    }

    public async Task<AssistantConnection?> FindByKeyAsync(string key, CancellationToken ct = default)
    {
        var keyHash = HashKey(key);
        var now = _clock.GetUtcNow();
        return (await _inner.ListAsync(ct)).FirstOrDefault(c => ResetTokenGenerator.HashesEqual(c.KeyHash, keyHash) && c.IsOpen(now));
    }

    public async Task<bool> MarkUsedAsync(string id, CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow();
        var open = false;
        await ChangeAsync(id, c =>
        {
            open = c.IsOpen(now);
            // To the minute is enough. Many sessions opened at the same moment would otherwise keep
            // each other from being saved, and "Disconnect" too.
            if (!open || now - c.LastUsedAt < TimeSpan.FromMinutes(1)) return false;
            c.LastUsedAt = now;
            return true;
        }, ct);
        return open;
    }

    public async Task<bool> IsOpenAsync(string id, CancellationToken ct = default)
    {
        var (connection, _) = await _inner.GetWithEtagAsync(id, ct);
        return connection is not null && connection.IsOpen(_clock.GetUtcNow());
    }

    public async Task<List<AssistantConnection>> ListOpenAsync(Admin admin, CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow();
        return (await _inner.ListAsync(ct))
            .Where(c => c.AdminId == admin.Id && c.IsOpen(now) && c.StillBelongsTo(admin))
            .OrderByDescending(c => c.CreatedAt)
            .ToList();
    }

    public async Task EndAllAsync(string adminId)
    {
        var now = _clock.GetUtcNow();
        foreach (var connection in (await _inner.ListAsync()).Where(c => c.AdminId == adminId && c.EndedAt is null).ToList())
        {
            await ChangeAsync(connection.Id, c =>
            {
                if (c.EndedAt is not null) return false;
                c.EndedAt = now;
                return true;
            }, CancellationToken.None);
        }
    }

    // With the secret of the sessions: a new AUTH_TOKEN_SECRET signs everyone out, and ends these too.
    private string HashKey(string key) =>
        Convert.ToHexString(HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(key))).ToLowerInvariant();

    /// <summary>
    /// Every write after the first goes through here: it is saved only while the row is still the
    /// one that was read, and otherwise decided again on the new one. So a code works once, and
    /// nothing writes over a connection that was ended meanwhile. Null when the row is gone or
    /// <paramref name="change"/> says no.
    /// </summary>
    private async Task<AssistantConnection?> ChangeAsync(string id, Func<AssistantConnection, bool> change, CancellationToken ct)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var (connection, etag) = await _inner.GetWithEtagAsync(id, ct);
            if (connection is null || !change(connection)) return null;
            if (await _inner.TryUpdateIfUnchangedAsync(connection, etag, ct)) return connection;
        }
        throw new InvalidOperationException($"Assistant connection {id} could not be saved.");
    }

    private sealed class InnerStore : JsonTableStore<AssistantConnection>
    {
        public InnerStore(string conn, string table, string filePath, bool fileDisabled, ILogger logger)
            : base(conn, table, filePath, fileDisabled, logger) { }

        protected override string Partition => "assistant";
        protected override string GetId(AssistantConnection item) => item.Id;
        protected override string? GetConcurrencyToken(AssistantConnection item) => item.RowVersion;
        protected override void SetConcurrencyToken(AssistantConnection item, string token) => item.RowVersion = token;
    }
}
