using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;

namespace Pavillon46.Api.Services;

public interface IApplicantStore
{
    Task<Applicant> AddAsync(Applicant applicant, CancellationToken ct = default);
    Task<Applicant> UpsertAsync(Applicant applicant, CancellationToken ct = default);
    Task<Applicant?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<List<Applicant>> ListAsync(CancellationToken ct = default);
    Task<List<Applicant>> ListByReferrerAsync(string memberId, CancellationToken ct = default);
    /// <summary>Every applicant with this email address (any case), newest first.</summary>
    Task<List<Applicant>> ListByEmailAsync(string email, CancellationToken ct = default);
    Task DeleteAsync(string id, CancellationToken ct = default);
}

public class ApplicantStore : IApplicantStore
{
    private readonly InnerStore _inner;

    public ApplicantStore(IOptions<AzureStorageOptions> storage, IOptions<AuthOptions> auth, ILogger<ApplicantStore> logger)
    {
        _inner = new InnerStore(
            storage.Value.ConnectionString,
            storage.Value.ApplicantsTableName,
            auth.Value.FilePath is { Length: > 0 } p ? Path.Combine(Path.GetDirectoryName(p) ?? "", "applicants.jsonl") : "",
            auth.Value.DisableFileStorage,
            logger);
    }

    public Task<Applicant> AddAsync(Applicant applicant, CancellationToken ct = default) => UpsertAsync(applicant, ct);

    public async Task<Applicant> UpsertAsync(Applicant applicant, CancellationToken ct = default)
    {
        await _inner.UpsertAsync(applicant, ct);
        return applicant;
    }

    public async Task<Applicant?> GetByIdAsync(string id, CancellationToken ct = default) => Read(await _inner.GetByIdAsync(id, ct));

    public async Task<List<Applicant>> ListAsync(CancellationToken ct = default)
    {
        var all = await _inner.ListAsync(ct);
        return all.Select(a => Read(a)!).OrderByDescending(a => a.CreatedAt, StringComparer.Ordinal).ToList();
    }

    public async Task<List<Applicant>> ListByReferrerAsync(string memberId, CancellationToken ct = default)
    {
        var all = await ListAsync(ct);
        return all.Where(a => string.Equals(a.ReferrerMemberId, memberId, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public async Task<List<Applicant>> ListByEmailAsync(string email, CancellationToken ct = default)
    {
        var wanted = (email ?? "").Trim();
        if (wanted.Length == 0) return new();
        var all = await ListAsync(ct);
        return all.Where(a => string.Equals((a.Email ?? "").Trim(), wanted, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public Task DeleteAsync(string id, CancellationToken ct = default) => _inner.DeleteAsync(id, ct);

    // The referrer's code in its P46- form, as the member store gives it (see ReferralCodes).
    private static Applicant? Read(Applicant? applicant)
    {
        if (applicant is not null) applicant.ReferralCode = ReferralCodes.Canonical(applicant.ReferralCode);
        return applicant;
    }

    private sealed class InnerStore : JsonTableStore<Applicant>
    {
        public InnerStore(string conn, string table, string filePath, bool fileDisabled, ILogger logger)
            : base(conn, table, filePath, fileDisabled, logger) { }

        protected override string Partition => "applicant";
        protected override string GetId(Applicant item) => item.Id;
    }
}
