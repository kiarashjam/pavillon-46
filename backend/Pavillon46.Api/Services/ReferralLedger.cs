using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;

namespace Pavillon46.Api.Services;

/// <summary>What a member typed on the portal's referral form, already cleaned.</summary>
public sealed record PortalReferral(
    string FirstName,
    string LastName,
    string Email,
    string Phone,
    string City,
    string Message,
    string Language);

/// <summary>
/// What became of a referral from the portal. <see cref="AlreadyReferredByYou"/>: this member had
/// referred this address before, and nothing was recorded. Otherwise <see cref="Applicant"/> is the
/// row that now holds the referral; <see cref="FirstReferral"/> says nobody knew the address before
/// (not a member, never referred by anyone), so the person may be told they were referred; and
/// <see cref="Language"/> is the language to tell the CRM and to write to them in: their own when
/// known here, else the one the member chose.
/// </summary>
public sealed record PortalReferralResult(bool AlreadyReferredByYou, Applicant? Applicant, bool FirstReferral, string Language);

/// <summary>
/// Who referred whom, as the portal keeps it: an <see cref="Applicant"/> row naming the referring
/// member, which the member sees under their referrals and the admin console under Referrals, and
/// counts that are kept on the referrer (referrals, accepted referrals, bonus points).
/// </summary>
/// <remarks>
/// A referral never tells the member anything about the person they referred (security rule 1):
/// already a member, on the waitlist, or referred by someone else, it is recorded and shown like
/// any other, pending. The club's team decides in CadenceE who is credited ("Referred by" on the
/// lead, and the conversion); <see cref="CreditJoinAsync"/> applies that decision and closes the
/// other members' referrals of the same person as "declined", which their portal shows as "Not
/// retained".
/// </remarks>
public interface IReferralLedger
{
    /// <summary>
    /// A friend who used a member's code on the public form: recorded as that member's pending
    /// referral, once per person and referrer. Null when there is no email to record it under, or
    /// only the member's own.
    /// </summary>
    Task<RecordedReferral?> RecordPendingAsync(Member referrer, string firstName, string lastName, string email, string phone, string language, CancellationToken ct = default);

    /// <summary>
    /// A referral from the member portal's form. Recorded as this member's pending referral,
    /// whoever the person is; a waitlist applicant nobody has referred yet, still pending, becomes
    /// this member's referral rather than getting a second row.
    /// </summary>
    Task<PortalReferralResult> RecordFromPortalAsync(Member referrer, PortalReferral referral, CancellationToken ct = default);

    /// <summary>
    /// The member joined: CadenceE welcomed them, or said afterwards who referred them. The
    /// referral of the referrer the CRM names is accepted (one is made when this site has none),
    /// else the first one recorded here, and its referrer rewarded once. The other members'
    /// pending referrals of this person are closed. Returns whether a referral was credited or
    /// found already credited.
    /// </summary>
    Task<bool> CreditJoinAsync(Member member, CadenceReferrer? referrer, CancellationToken ct = default);

    /// <summary>
    /// The club's team recorded in CadenceE who referred someone who has not joined yet — a
    /// referral a member passed on by text or by phone rather than through the portal. It is
    /// recorded as that member's pending referral, like one from the public form, so the member
    /// sees it before the person signs; <see cref="CreditJoinAsync"/> credits it when they do.
    /// Returns whether the CRM named a member of this site and the person has an email to keep
    /// the referral under.
    /// </summary>
    Task<bool> RecordFromCrmAsync(CadenceReferrer? referrer, string firstName, string lastName, string email, string phone, CancellationToken ct = default);

    /// <summary>
    /// Waits until nobody else changes the waitlist, and keeps it so until the result is disposed.
    /// Whoever reads an entry and saves it whole does both in one turn: otherwise it takes back what
    /// was saved in between, and a member could be rewarded twice.
    /// </summary>
    Task<IDisposable> TurnAsync(CancellationToken ct = default);

    /// <summary>
    /// Saves an entry with the answer that an administrator gives by hand. The first time it is
    /// accepted, the member who referred the person is rewarded; returns whether that was now.
    /// Only in a turn (<see cref="TurnAsync"/>), with the entry read in it.
    /// </summary>
    Task<bool> AnswerAsync(Applicant applicant, string status, string by, CancellationToken ct = default);
}

/// <summary>The entry that holds a referral. Not changed: this member referred them before. Not new: they were on the waitlist alone.</summary>
public sealed record RecordedReferral(Applicant Entry, bool Changed, bool NewEntry);

public sealed class ReferralLedger : IReferralLedger
{
    // One change at a time: two deliveries of the same handoff must not reward twice, and two
    // members referring the same waitlist applicant at once must not both take their row.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly IMemberStore _members;
    private readonly IApplicantStore _applicants;
    private readonly AuthOptions _auth;
    private readonly ILogger<ReferralLedger> _logger;

    public ReferralLedger(IMemberStore members, IApplicantStore applicants, IOptions<AuthOptions> auth, ILogger<ReferralLedger> logger)
    {
        _members = members;
        _applicants = applicants;
        _auth = auth.Value;
        _logger = logger;
    }

    public async Task<RecordedReferral?> RecordPendingAsync(Member referrer, string firstName, string lastName, string email, string phone, string language, CancellationToken ct = default)
    {
        email = email.Trim();
        if (email.Length == 0 || Same(email, referrer.Email)) return null;
        await Gate.WaitAsync(ct);
        try
        {
            var all = await _applicants.ListAsync(ct);
            if (all.FirstOrDefault(a => Same(a.Email, email) && a.ReferrerMemberId == referrer.Id) is { } before) return new RecordedReferral(before, false, false);
            var now = DateTime.UtcNow.ToString("o");
            // Signed up before, alone, and still waiting: that row is now this member's referral,
            // shown to them as this sign-up.
            var waiting = Waiting(all, email);
            var entry = waiting ?? New(referrer, firstName, lastName, email, phone, language, now);
            if (waiting is not null)
            {
                Attach(waiting, referrer, new ReferralAsTyped
                {
                    FirstName = firstName.Trim(),
                    LastName = lastName.Trim(),
                    Email = email,
                    Phone = phone.Trim(),
                    ReferredAt = now,
                }, now);
                await _applicants.UpsertAsync(waiting, ct);
            }
            else
            {
                await _applicants.AddAsync(entry, ct);
            }
            await CountAsync(referrer.Id, referrals: 1, accepted: 0, now, ct);
            _logger.LogInformation("referral.pending referrer={ReferrerId}", referrer.Id);
            return new RecordedReferral(entry, true, waiting is null);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<PortalReferralResult> RecordFromPortalAsync(Member referrer, PortalReferral referral, CancellationToken ct = default)
    {
        var email = referral.Email.Trim();
        var chosen = referral.Language == "en" ? "en" : "fr";
        await Gate.WaitAsync(ct);
        try
        {
            var all = await _applicants.ListAsync(ct);
            var now = DateTime.UtcNow.ToString("o");
            Applicant? applicant = null;
            var first = true;
            var language = chosen;

            // Without an email there is nobody to match: a phone-only referral is always a new row.
            if (email.Length > 0)
            {
                var same = all.Where(a => Same(a.Email, email)).OrderBy(a => a.CreatedAt, StringComparer.Ordinal).ToList();
                // Telling the member they referred this person already reveals nothing new.
                if (same.Any(a => a.ReferrerMemberId == referrer.Id))
                    return new PortalReferralResult(true, null, false, chosen);

                var member = await _members.GetByEmailAsync(email, ct);
                first = member is null && !same.Any(a => !string.IsNullOrEmpty(a.ReferrerMemberId));
                // The person's own language when this site knows them; the member's choice is a guess.
                language = member?.PreferredLanguage ?? same.FirstOrDefault()?.PreferredLanguage ?? chosen;
                language = language == "en" ? "en" : "fr";

                if (Waiting(same, email) is { } waiting)
                {
                    Attach(waiting, referrer, new ReferralAsTyped
                    {
                        FirstName = referral.FirstName,
                        LastName = referral.LastName,
                        Email = email,
                        Phone = referral.Phone,
                        City = referral.City,
                        Message = referral.Message,
                        ReferredAt = now,
                    }, now);
                    if (waiting.Phone.Length == 0) waiting.Phone = referral.Phone;
                    if (waiting.City.Length == 0) waiting.City = referral.City;
                    if (referral.Message.Length > 0)
                        waiting.Message = waiting.Message.Length == 0 ? referral.Message : $"{waiting.Message}\n\n{referral.Message}";
                    await _applicants.UpsertAsync(waiting, ct);
                    applicant = waiting;
                }
            }

            if (applicant is null)
            {
                applicant = New(referrer, referral.FirstName, referral.LastName, email, referral.Phone, chosen, now);
                applicant.City = referral.City;
                applicant.Message = referral.Message;
                await _applicants.AddAsync(applicant, ct);
            }

            await CountAsync(referrer.Id, referrals: 1, accepted: 0, now, ct);
            _logger.LogInformation("referral.recorded referrer={ReferrerId} applicant={ApplicantId} first={First}", referrer.Id, applicant.Id, first);
            return new PortalReferralResult(false, applicant, first, language);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<bool> CreditJoinAsync(Member member, CadenceReferrer? referrer, CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var by = await ResolveAsync(referrer, ct);
            if (by != null && by.Id == member.Id) by = null;

            var all = await _applicants.ListAsync(ct);
            // Oldest first: when the CRM names nobody, the first referral recorded here is credited.
            var mine = all.Where(a => Same(a.Email, member.Email)).OrderBy(a => a.CreatedAt, StringComparer.Ordinal).ToList();
            var now = DateTime.UtcNow.ToString("o");

            // Credited already (an earlier delivery, or an admin): that stands, and nobody is rewarded twice.
            // An answer that was taken back credits nobody until it is given again.
            var credited = mine.FirstOrDefault(a => a.BonusAwarded && a.Status == "accepted" && !string.IsNullOrEmpty(a.ReferrerMemberId));
            if (credited != null)
            {
                if (by != null && credited.ReferrerMemberId != by.Id)
                    _logger.LogInformation("referral.kept applicant={ApplicantId}: credited to {Kept} already, the CRM names {Named}", credited.Id, credited.ReferrerMemberId, by.Id);
                await CloseOthersAsync(mine, credited, now, ct);
                return true;
            }

            // The team's choice in the CRM: the referral of the member it names.
            var applicant = by == null ? null : mine.FirstOrDefault(a => a.ReferrerMemberId == by.Id);
            if (applicant == null && by != null)
            {
                // None from them here: the person's own row becomes their referral, else one is made.
                applicant = mine.FirstOrDefault(a => string.IsNullOrEmpty(a.ReferrerMemberId));
                if (applicant != null)
                {
                    Attach(applicant, by, new ReferralAsTyped { FirstName = member.FirstName, LastName = member.LastName, Email = member.Email, Phone = member.Phone, Message = Applicant.ReferredInTheCrm, ReferredAt = now }, now);
                }
                else
                {
                    applicant = New(by, member.FirstName, member.LastName, member.Email, member.Phone, member.PreferredLanguage, now);
                    applicant.Message = Applicant.ReferredInTheCrm;
                    mine.Add(applicant);
                }
                await CountAsync(by.Id, referrals: 1, accepted: 0, now, ct);
            }
            // The CRM names nobody (or nobody who is a member here): the first referral recorded here.
            applicant ??= mine.FirstOrDefault(a => !string.IsNullOrEmpty(a.ReferrerMemberId)) ?? mine.FirstOrDefault();
            if (applicant == null) return false;

            await AcceptAsync(applicant, by: "", now, ct);
            if (!string.IsNullOrEmpty(applicant.ReferrerMemberId)) await CloseOthersAsync(mine, applicant, now, ct);
            return !string.IsNullOrEmpty(applicant.ReferrerMemberId);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<bool> RecordFromCrmAsync(CadenceReferrer? referrer, string firstName, string lastName, string email, string phone, CancellationToken ct = default)
    {
        // The ledger keys a referral on the person's email: without one there is nothing to
        // match when they sign, so nothing is recorded.
        if (string.IsNullOrWhiteSpace(email)) return false;
        var by = await ResolveAsync(referrer, ct);
        if (by is null) return false;
        // No email to the person and nothing back to the CRM: the team took this referral down
        // themselves and is already in touch. The CRM does not send their language here.
        await RecordPendingAsync(by, firstName, lastName, email, phone, "fr", ct);
        return true;
    }

    public async Task<IDisposable> TurnAsync(CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct);
        return new Turn();
    }

    private sealed class Turn : IDisposable
    {
        public void Dispose() => Gate.Release();
    }

    public async Task<bool> AnswerAsync(Applicant applicant, string status, string by, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow.ToString("o");
        if (status == "accepted" && applicant.Status != "accepted") return await AcceptAsync(applicant, by, now, ct);
        SetStatus(applicant, status, by, now);
        await _applicants.UpsertAsync(applicant, ct);
        return false;
    }

    /// <summary>Saves an entry as accepted and rewards the member who referred the person, once. Returns whether it did.</summary>
    private async Task<bool> AcceptAsync(Applicant applicant, string by, string now, CancellationToken ct)
    {
        var rewarded = applicant.BonusAwarded || string.IsNullOrEmpty(applicant.ReferrerMemberId) ? null : await _members.GetByIdAsync(applicant.ReferrerMemberId, ct);
        SetStatus(applicant, "accepted", by, now);
        applicant.BonusAwarded |= rewarded != null;
        // The entry first: if the second save fails the member's counter is one short, but nobody is rewarded twice.
        await _applicants.UpsertAsync(applicant, ct);
        if (rewarded == null) return false;
        await CountAsync(rewarded.Id, referrals: 0, accepted: 1, now, ct);
        _logger.LogInformation("referral.credited referrer={ReferrerId} applicant={ApplicantId}", rewarded.Id, applicant.Id);
        return true;
    }

    private static void SetStatus(Applicant applicant, string status, string by, string now)
    {
        if (applicant.Status != status) (applicant.Status, applicant.StatusChangedAt, applicant.StatusChangedBy) = (status, now, by);
        applicant.UpdatedAt = now;
    }

    // Added to the member's row as it is now: the caller may have read it before its turn came.
    private Task CountAsync(string memberId, int referrals, int accepted, string now, CancellationToken ct) =>
        _members.UpdateAsync(memberId, member =>
        {
            member.ReferralCount += referrals;
            member.SuccessfulReferrals += accepted;
            member.BonusPoints += accepted * _auth.ReferralBonusPoints;
            member.UpdatedAt = now;
            return true;
        }, ct);

    /// <summary>
    /// The other members' referrals of the same person, still open, are not retained: "declined",
    /// the status the admin console already gives an applicant the club does not take on. Their
    /// portals show "Not retained" and name nobody.
    /// </summary>
    private async Task CloseOthersAsync(List<Applicant> rows, Applicant credited, string now, CancellationToken ct)
    {
        foreach (var other in rows)
        {
            if (ReferenceEquals(other, credited) || other.Id == credited.Id) continue;
            if (string.IsNullOrEmpty(other.ReferrerMemberId) || other.ReferrerMemberId == credited.ReferrerMemberId) continue;
            if (other.Status is not ("pending" or "reviewing")) continue;
            SetStatus(other, "declined", by: "", now);
            await _applicants.UpsertAsync(other, ct);
            _logger.LogInformation("referral.not_retained applicant={ApplicantId} referrer={ReferrerId}", other.Id, other.ReferrerMemberId);
        }
    }

    /// <summary>
    /// The person's own waitlist row that nobody has referred yet and the club has not started on
    /// (still pending), oldest first; or null.
    /// </summary>
    private static Applicant? Waiting(IEnumerable<Applicant> rows, string email) =>
        rows.Where(a => Same(a.Email, email) && string.IsNullOrEmpty(a.ReferrerMemberId) && a.Status == "pending")
            .OrderBy(a => a.CreatedAt, StringComparer.Ordinal)
            .FirstOrDefault();

    private static void Attach(Applicant applicant, Member referrer, ReferralAsTyped typed, string now)
    {
        applicant.ReferrerMemberId = referrer.Id;
        applicant.ReferrerName = $"{referrer.FirstName} {referrer.LastName}".Trim();
        applicant.ReferrerEmail = referrer.Email;
        applicant.ReferralCode = referrer.ReferralCode;
        applicant.AsReferred = typed;
        applicant.UpdatedAt = now;
    }

    /// <summary>The referring member: by their code (P46- or an old PAV- one), else by their email.</summary>
    private async Task<Member?> ResolveAsync(CadenceReferrer? referrer, CancellationToken ct)
    {
        if (referrer == null) return null;
        if (!string.IsNullOrWhiteSpace(referrer.ReferralCode)
            && await _members.GetByReferralCodeAsync(referrer.ReferralCode.Trim(), ct) is { } byCode)
            return byCode;
        return string.IsNullOrWhiteSpace(referrer.Email) ? null : await _members.GetByEmailAsync(referrer.Email.Trim(), ct);
    }

    private static Applicant New(Member referrer, string firstName, string lastName, string email, string phone, string language, string now) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        FirstName = firstName.Trim(),
        LastName = lastName.Trim(),
        Email = email.Trim(),
        Phone = phone.Trim(),
        ReferralCode = referrer.ReferralCode,
        ApplicationCode = PasswordHasher.GenerateApplicationCode(),
        ReferrerMemberId = referrer.Id,
        ReferrerName = $"{referrer.FirstName} {referrer.LastName}".Trim(),
        ReferrerEmail = referrer.Email,
        PreferredLanguage = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "fr",
        CreatedAt = now,
        UpdatedAt = now,
    };

    private static bool Same(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
