using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;

namespace Pavillon46.Api.Services;

public interface IMemberStore
{
    Task<Member> UpsertAsync(Member member, CancellationToken ct = default);
    Task<Member?> GetByIdAsync(string id, CancellationToken ct = default);

    /// <summary>Changes the account as it is now (<see cref="JsonTableStore{T}.UpdateAsync"/>). The id as it is stored.</summary>
    Task<Member?> UpdateAsync(string id, Func<Member, bool> change, CancellationToken ct = default);

    /// <summary>
    /// Notes a sign-in on the account as it is now, not as it was before the password was checked:
    /// writing the old row back would undo a closed account or a new password. False when the
    /// account was closed, deleted or given another password meanwhile.
    /// </summary>
    Task<bool> NoteSignInAsync(Member seen, CancellationToken ct = default);
    Task<Member?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<Member?> GetByReferralCodeAsync(string code, CancellationToken ct = default);
    Task<List<Member>> ListAsync(CancellationToken ct = default);
    Task DeleteAsync(string id, CancellationToken ct = default);

    /// <summary>Reads one row to prove the store answers; returns the backend's name. For <c>/health</c>.</summary>
    Task<string> ProbeAsync(CancellationToken ct = default);
}

public class MemberStore : IMemberStore
{
    private readonly InnerStore _inner;

    public MemberStore(IOptions<AzureStorageOptions> storage, IOptions<AuthOptions> auth, ILogger<MemberStore> logger)
    {
        _inner = new InnerStore(
            storage.Value.ConnectionString,
            storage.Value.MembersTableName,
            auth.Value.FilePath is { Length: > 0 } p ? Path.Combine(Path.GetDirectoryName(p) ?? "", "members.jsonl") : "",
            auth.Value.DisableFileStorage,
            logger);
    }

    public async Task<Member> UpsertAsync(Member member, CancellationToken ct = default)
    {
        await _inner.UpsertAsync(member, ct);
        return member;
    }

    public async Task<Member?> UpdateAsync(string id, Func<Member, bool> change, CancellationToken ct = default) =>
        Read(await _inner.UpdateAsync(id, change, ct));

    public async Task<bool> NoteSignInAsync(Member seen, CancellationToken ct = default)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var (now, etag) = await _inner.GetWithEtagAsync(seen.Id, ct);
            if (now is null || !string.Equals(now.Status, "active", StringComparison.OrdinalIgnoreCase) || now.PasswordHash != seen.PasswordHash) return false;
            now.LastLoginAt = seen.LastLoginAt;
            if (await _inner.TryUpdateIfUnchangedAsync(now, etag, ct)) break;
        }
        return true;
    }

    public async Task<Member?> GetByIdAsync(string id, CancellationToken ct = default) =>
        Read(await _inner.GetByIdAsync(id, ct));

    public async Task<Member?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var needle = email.Trim().ToLowerInvariant();
        var all = await ListAsync(ct);
        return all.FirstOrDefault(m => m.Email.Trim().ToLowerInvariant() == needle);
    }

    /// <summary>
    /// The member with this code: "P46-7KQ" and an old "PAV-7KQ" are the same code, in any case
    /// (<see cref="ReferralCodes"/>).
    /// </summary>
    public async Task<Member?> GetByReferralCodeAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var all = await _inner.ListAsync(ct);
        var matches = all.Where(m => ReferralCodes.Same(m.ReferralCode, code)).ToList();
        // Two rows sharing characters could only come from an old instance still drawing "PAV-"
        // codes while a new one drew "P46-" ones, during a deploy. The code exactly as typed wins.
        var match = matches.Count > 1
            ? matches.FirstOrDefault(m => string.Equals(m.ReferralCode.Trim(), code.Trim(), StringComparison.OrdinalIgnoreCase)) ?? matches[0]
            : matches.FirstOrDefault();
        return Read(match);
    }

    public async Task<List<Member>> ListAsync(CancellationToken ct = default)
    {
        var all = await _inner.ListAsync(ct);
        foreach (var m in all) Read(m);
        return all;
    }

    public Task DeleteAsync(string id, CancellationToken ct = default) => _inner.DeleteAsync(id, ct);

    public Task<string> ProbeAsync(CancellationToken ct = default) => _inner.ProbeAsync(ct);

    // Every member leaves the store with their referral code in its P46- form; the next save of
    // the row writes it so. See ReferralCodes for why codes are renamed this way.
    private static Member? Read(Member? member)
    {
        if (member is not null) member.ReferralCode = ReferralCodes.Canonical(member.ReferralCode);
        return member;
    }

    private sealed class InnerStore : JsonTableStore<Member>
    {
        public InnerStore(string conn, string table, string filePath, bool fileDisabled, ILogger logger)
            : base(conn, table, filePath, fileDisabled, logger) { }

        protected override string Partition => "member";
        protected override string GetId(Member item) => item.Id;
    }
}
