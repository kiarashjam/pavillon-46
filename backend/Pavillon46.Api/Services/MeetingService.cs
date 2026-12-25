using Microsoft.Extensions.Options;
using Pavillon46.Api.Assistant;
using Pavillon46.Api.Localization;
using Pavillon46.Api.Models;

namespace Pavillon46.Api.Services;

public interface IMeetingService
{
    /// <summary>Plans every date from <paramref name="from"/> to <paramref name="to"/>, inclusive.</summary>
    Task<(MeetingSettings Settings, List<MeetingCalendar.DayPlan> Days)> PlanAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>
    /// Saves a meeting request: it holds its slot, the person is told it was
    /// received, the team and the CRM are told it waits for an answer.
    /// </summary>
    Task<MeetingBookingResult> BookAsync(MeetingBookingRequest request, CancellationToken ct = default);

    /// <summary>
    /// The team's answer to a request. Approving confirms the meeting and emails
    /// the person the confirmation; declining frees the slot and emails them a
    /// link to choose another time. Either way the CRM is told. Null when there
    /// is no such booking. <paramref name="by"/> is the admin's id, or empty when
    /// the answer was given in the CRM.
    /// </summary>
    Task<MeetingDecisionResult?> DecideAsync(string id, bool approve, string by, CancellationToken ct = default);

    /// <summary>The booking with this id, as stored; null when there is none.</summary>
    Task<MeetingBooking?> FindBookingAsync(string id, CancellationToken ct = default);

    /// <summary>
    /// The people who take meetings now: the hosts switched on whose admin
    /// account is still active, under the name that account has today.
    /// </summary>
    Task<List<MeetingHost>> ActiveHostsAsync(CancellationToken ct = default);

    /// <summary>
    /// Gives a request or a confirmed meeting to another host. Null when there
    /// is no such booking; otherwise the booking, with a refusal when it stays
    /// as it was: "unknown_host", "closed" (declined or cancelled: nobody takes
    /// it) or "host_busy" (too close to another meeting of theirs).
    /// </summary>
    Task<(MeetingBooking Booking, string? Refusal)?> AssignHostAsync(string id, string hostId, CancellationToken ct = default);

    /// <summary>
    /// Who could take a meeting, for as many of them as asked: the calendar is
    /// read once. Only "another meeting too close" is refused by
    /// <see cref="AssignHostAsync"/>; the rest the team may decide otherwise.
    /// </summary>
    Task<WhoCouldTake> CouldTakeAsync(CancellationToken ct = default);

    /// <summary>
    /// Cancels a confirmed meeting still to come, frees its slot, emails the person
    /// and tells the CRM. Null when there is no such booking; otherwise the booking,
    /// with a refusal when it stays as it was: "not_confirmed" (still a request),
    /// "already_cancelled" (or declined) or "past".
    /// </summary>
    Task<MeetingDecisionResult?> CancelAsync(string id, string by, CancellationToken ct = default);

    /// <summary>
    /// Sets dates apart: their status ("open", "full", "closed", "default" to follow
    /// their weekday again, or null to leave it), and the people given, whose dates
    /// the caller changed. Returns the dates as they were and as they are now; with
    /// <paramref name="save"/> false nothing is saved, and they are as they would be.
    /// </summary>
    Task<(List<MeetingCalendar.DayPlan> Before, List<MeetingCalendar.DayPlan> After)> SetDaysAsync(
        IReadOnlyList<DateOnly> dates, string? status, IReadOnlyList<MeetingHost> people, bool save, CancellationToken ct = default);

    /// <summary>
    /// "Already on the waitlist? Get your booking link": emails one to a waitlist
    /// applicant or an active member, in their language, and to nobody else.
    /// Never throws, and its outcome is not returned: the caller answers the same
    /// whoever the address belongs to.
    /// </summary>
    Task SendBookingLinkAsync(string email, string language, CancellationToken ct = default);

    /// <summary>
    /// The same, for a member or an entry of the waitlist that the team names, and answered with
    /// what became of it. A second one within a day is refused: a repeated call is not a second email.
    /// </summary>
    Task<BookingLinkSent> SendBookingLinkToAsync(string kind, string id, CancellationToken ct = default);

    /// <summary>
    /// The booking link for someone who has just joined the waitlist, while the
    /// meeting settings ask for the waitlist first; null otherwise, or when links
    /// cannot be signed.
    /// </summary>
    Task<(string Token, string Url)?> WaitlistBookingLinkAsync(string email, string firstName, string lastName, string language, CancellationToken ct = default);
}

/// <summary>Everyone who takes meetings, with what speaks against giving them this one (null: nothing).</summary>
public delegate List<(MeetingHost Host, string? Against)> WhoCouldTake(MeetingBooking booking);

/// <summary>A booking link that the team had sent. <see cref="ValidUntil"/> is a Swiss day; without <see cref="Sent"/> there is none.</summary>
public sealed record BookingLinkSent(string Id, string Name, string To, string Language, bool Sent, string? ValidUntil);

public sealed record MeetingBookingResult(
    MeetingBooking? Booking,
    // 400 for invalid input, 403 when the waitlist comes first and there is no
    // invitation or booking link, 409 when the slot is not (or no longer) free
    // ("slot_unavailable"), or free but not for the way to meet asked for
    // ("type_unavailable": nobody who meets that way is free then).
    int Status,
    string? ErrorType,
    string? Message,
    string? Field = null);

/// <summary>
/// What became of a decision. <see cref="Refusal"/> is null when the booking now
/// stands as asked: just decided (<see cref="Changed"/>), or already so, which a
/// repeated click or a retried call from the CRM must not turn into an error or
/// a second email. Otherwise "not_pending" (it was answered the other way, or
/// cancelled since) or "past" (approving a time that has gone by).
/// </summary>
public sealed record MeetingDecisionResult(MeetingBooking Booking, bool Changed, bool Emailed, string? Refusal = null);

/// <summary>
/// Requesting, deciding, cancelling and planning. Requests are checked and
/// saved under one lock, so two people choosing the same slot at the same
/// moment cannot both get it.
/// </summary>
/// <remarks>
/// The lock is in-process: right for the single App Service instance this API
/// runs on. Scaling out would need the check moved into storage (a conditional
/// insert keyed by the slot).
/// </remarks>
public class MeetingService : IMeetingService
{
    private readonly IMeetingStore _store;
    private readonly IMeetingInviteService _invites;
    private readonly IMeetingLinkTokenService _links;
    private readonly IMeetingEmailService _emails;
    private readonly IMeetingCrmNotifier _crm;
    private readonly IMemberStore _members;
    private readonly IApplicantStore _applicants;
    private readonly IAdminStore _admins;
    private readonly SiteOptions _site;
    private readonly ILogger<MeetingService> _logger;
    private readonly SemaphoreSlim _bookingGate = new(1, 1);

    // When the team last had a booking link sent to an address.
    private readonly Dictionary<string, DateTime> _linksSent = new(StringComparer.OrdinalIgnoreCase);

    public MeetingService(
        IMeetingStore store,
        IMeetingInviteService invites,
        IMeetingLinkTokenService links,
        IMeetingEmailService emails,
        IMeetingCrmNotifier crm,
        IMemberStore members,
        IApplicantStore applicants,
        IAdminStore admins,
        IOptions<SiteOptions> site,
        ILogger<MeetingService> logger)
    {
        _store = store;
        _invites = invites;
        _links = links;
        _emails = emails;
        _crm = crm;
        _members = members;
        _applicants = applicants;
        _admins = admins;
        _site = site.Value;
        _logger = logger;
    }

    public async Task<(MeetingSettings Settings, List<MeetingCalendar.DayPlan> Days)> PlanAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var calendar = await ReadCalendarAsync(ct);
        return (calendar.Settings, calendar.Plan(Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays)));
    }

    /// <summary>All that decides how a date looks, read once.</summary>
    private sealed record Calendar(
        MeetingSettings Settings,
        Dictionary<string, MeetingDayOverride> Overrides,
        ILookup<string, MeetingBooking> Bookings,
        List<MeetingHost> Hosts,
        DateTime Now)
    {
        public List<MeetingCalendar.DayPlan> Plan(IEnumerable<DateOnly> dates) => dates.Select(date =>
        {
            var key = MeetingCalendar.FormatDate(date);
            return MeetingCalendar.PlanDay(date, Settings, Overrides.GetValueOrDefault(key), Bookings[key], Now, Hosts);
        }).ToList();
    }

    private async Task<Calendar> ReadCalendarAsync(CancellationToken ct)
    {
        var settings = await _store.GetSettingsAsync(ct);
        var overrides = (await _store.ListDayOverridesAsync(ct))
            .Where(o => !string.IsNullOrEmpty(o.Id))
            .GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.Last());
        var bookings = (await _store.ListBookingsAsync(ct)).Where(b => b.HoldsSlot()).ToLookup(b => b.Date);
        return new Calendar(settings, overrides, bookings, await ActiveHostsAsync(ct), DateTime.UtcNow);
    }

    public async Task<List<MeetingHost>> ActiveHostsAsync(CancellationToken ct = default) =>
        await ActiveAsync(await _store.ListHostsAsync(ct), ct);

    private async Task<List<MeetingHost>> ActiveAsync(IEnumerable<MeetingHost> all, CancellationToken ct)
    {
        var hosts = all.Where(h => h.Active).ToList();
        if (hosts.Count == 0) return hosts;
        // A host is an admin: one whose account was removed or switched off
        // takes no meeting, whatever their saved hours say.
        var admins = (await _admins.ListAsync(ct)).Where(a => a.IsActive()).ToDictionary(a => a.Id, StringComparer.Ordinal);
        var active = new List<MeetingHost>();
        foreach (var h in hosts)
        {
            if (!admins.TryGetValue(h.Id, out var admin)) continue;
            h.Name = HostName(admin);
            active.Add(h);
        }
        return active;
    }

    /// <summary>An admin as the team reads them: their name, else the part of their address before the @.</summary>
    public static string HostName(Admin admin)
    {
        var name = $"{admin.FirstName} {admin.LastName}".Trim();
        if (name.Length > 0) return name;
        var at = (admin.Email ?? "").IndexOf('@');
        return at > 0 ? admin.Email![..at] : "Admin";
    }

    public async Task<MeetingBookingResult> BookAsync(MeetingBookingRequest request, CancellationToken ct = default)
    {
        static MeetingBookingResult Invalid(string field, string message) => new(null, 400, "invalid_booking", message, field);

        // A valid invitation links the request to its CRM lead; a booking link
        // this site signed vouches for a waitlist applicant or a member. Anything
        // else (no token, a forged or expired one) asks as a direct visitor —
        // unless the waitlist comes first, when it may not ask at all.
        var invite = string.IsNullOrWhiteSpace(request.Invite) ? null : _invites.Verify(request.Invite);
        var link = invite is null && !string.IsNullOrWhiteSpace(request.Link) ? _links.Verify(request.Link) : null;
        var settings = await _store.GetSettingsAsync(ct);
        if (settings.WaitlistRequired && invite is null && link is null)
        {
            return new MeetingBookingResult(null, 403, "waitlist_required",
                "Meetings are for people on the waitlist. Join it, or ask for your booking link.");
        }

        if (!MeetingCalendar.TryParseDate(request.Date, out var date)) return Invalid("date", "Choose a day.");
        if (!MeetingCalendar.TryParseTime(request.Time, out var time)) return Invalid("time", "Choose a time.");

        // Left out (a page from before the choice): in person, if it is offered.
        var kind = string.IsNullOrWhiteSpace(request.MeetingType) ? MeetingKinds.InPerson : request.MeetingType.Trim().ToLowerInvariant();
        if (!MeetingKinds.IsKind(kind) || !settings.MeetingTypes.Contains(kind)) return Invalid("meetingType", "Choose how you would like to meet.");
        // An address or a hotel is the person's to name: without it the team
        // would not know where to go. Kept for those two kinds only.
        var place = MeetingKinds.NeedsPlace(kind) ? MeetingRules.OneLine(request.Place) : "";
        if (MeetingKinds.NeedsPlace(kind) && place.Length is 0 or > MeetingRules.MaxPlaceLength)
            return Invalid("place", $"Tell us where you would like to meet, in under {MeetingRules.MaxPlaceLength} characters.");

        var firstName = MeetingRules.OneLine(request.FirstName);
        var lastName = MeetingRules.OneLine(request.LastName);
        if (firstName.Length == 0) firstName = invite?.FirstName ?? link?.FirstName ?? "";
        if (lastName.Length == 0) lastName = invite?.LastName ?? link?.LastName ?? "";
        // The invitation's address is the one its lead is known by in the CRM; a
        // booking link's is the one it was sent to, so it books for that person only.
        var email = invite is { Email.Length: > 0 } ? invite.Email : link?.Email ?? MeetingRules.OneLine(request.Email);
        // Required for every booking, so a phone call always has its number.
        var phone = MeetingRules.OneLine(request.Phone);
        var message = MeetingRules.Paragraphs(request.Message);

        if (firstName.Length is 0 or > MeetingRules.MaxNameLength) return Invalid("firstName", "Enter your first name.");
        if (lastName.Length is 0 or > MeetingRules.MaxNameLength) return Invalid("lastName", "Enter your last name.");
        if (!MeetingRules.IsEmail(email)) return Invalid("email", "Enter a valid email address.");
        if (!MeetingRules.IsPhone(phone)) return Invalid("phone", "Enter a valid phone number.");
        if (message.Length > MeetingRules.MaxMessageLength) return Invalid("message", $"Keep the message under {MeetingRules.MaxMessageLength} characters.");

        MeetingBooking booking;
        List<string> notify;
        await _bookingGate.WaitAsync(ct);
        try
        {
            var (current, days) = await PlanAsync(date, date, ct);
            var plan = days[0];
            var slot = MeetingCalendar.FormatTime(time);
            if (!plan.FreeSlots.Contains(slot))
            {
                return new MeetingBookingResult(null, 409, "slot_unavailable",
                    "This time is no longer available. Please choose another.");
            }
            // Free, but not this way: whoever meets like that is taken then, or
            // the buffer this way needs does not fit. The page offers a time
            // only the ways it can be held, so this is a race or an old page.
            if (!plan.Takers[slot].TryGetValue(kind, out var takers) || takers.Count == 0)
            {
                return new MeetingBookingResult(null, 409, "type_unavailable",
                    "This way to meet is not available at this time. Please choose another way or another time.");
            }
            // The first who can take it (MeetingCalendar.PlanDay orders them);
            // "" with no hosts, when nobody is named.
            var hostId = takers[0];
            var hostName = hostId.Length == 0 ? "" : (await ActiveHostsAsync(ct)).FirstOrDefault(h => h.Id == hostId)?.Name ?? "";

            booking = new MeetingBooking
            {
                Id = Guid.NewGuid().ToString("N"),
                Date = MeetingCalendar.FormatDate(date),
                Time = slot,
                DurationMinutes = current.SlotMinutes,
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                Phone = phone,
                Message = message,
                Language = EmailTranslations.NormalizeLang(request.Language),
                MeetingType = kind,
                Place = place,
                HostId = hostId,
                HostName = hostName,
                ViaBookingLink = link is not null,
                CrmLeadId = invite?.LeadId ?? "",
                CrmOrganizationId = invite?.OrganizationId ?? "",
                Code = invite?.Code ?? "",
                CrmBaseUrl = invite?.CrmBaseUrl ?? "",
                Status = MeetingStatuses.Requested,
                CreatedAt = DateTime.UtcNow.ToString("o"),
            };
            await _store.SaveBookingAsync(booking, ct);
            notify = current.NotifyEmails;
        }
        finally
        {
            _bookingGate.Release();
        }

        _logger.LogInformation("meetings.requested booking={Booking} date={Date} time={Time} type={Type} invitation={Invitation} link={Link} host={Host}",
            booking.Id, booking.Date, booking.Time, booking.MeetingType, booking.FromInvitation(), booking.ViaBookingLink, booking.HostId);

        // Whoever takes it is told with the team, at their own address.
        notify = await WithHostAsync(notify, booking.HostId);

        // Saved: from here nothing may fail the request. The CRM is told in the
        // background (and later, by the sweep, if it cannot be reached now); the
        // two emails are awaited (they log, never throw) so the acknowledgement
        // is on its way when the page says so.
        _crm.Enqueue(booking.Id);
        await Task.WhenAll(
            _emails.NotifyTeamAsync(booking, notify, CancellationToken.None),
            _emails.SendRequestReceivedAsync(booking, CancellationToken.None));

        return new MeetingBookingResult(booking, 200, null, null);
    }

    public async Task<MeetingDecisionResult?> DecideAsync(string id, bool approve, string by, CancellationToken ct = default)
    {
        var wanted = approve ? MeetingStatuses.Booked : MeetingStatuses.Declined;
        string? refusal = null;
        var changed = false;
        // UpdateBookingAsync re-reads and saves under the store's lock, so two
        // answers given at the same moment (the CRM and the console, a double
        // click) are decided one after the other: the second sees the first.
        var booking = await _store.UpdateBookingAsync(id, b =>
        {
            if (!b.IsRequested())
            {
                if (!string.Equals(b.Status, wanted, StringComparison.OrdinalIgnoreCase)) refusal = "not_pending";
                return false;
            }
            // "Your meeting is confirmed" for a time already gone would only
            // confuse; such a request can still be declined.
            if (approve && IsPast(b))
            {
                refusal = "past";
                return false;
            }
            b.Status = wanted;
            b.DecidedAt = DateTime.UtcNow.ToString("o");
            b.DecidedBy = by;
            // A new event for the CRM: it gets its own attempts, even if an
            // earlier post was refused.
            b.CrmHalted = false;
            b.CrmFailedRounds = 0;
            b.CrmNextAttemptAt = "";
            changed = true;
            return true;
        }, ct);
        if (booking is null) return null;
        if (!changed) return new MeetingDecisionResult(booking, false, false, refusal);

        _logger.LogInformation("meetings.decided booking={Booking} decision={Decision}", booking.Id, approve ? "approved" : "declined");
        _crm.Enqueue(booking.Id);
        var emailed = approve
            ? await _emails.SendConfirmationAsync(booking, CancellationToken.None)
            : await _emails.SendDeclinedAsync(booking, CancellationToken.None);
        return new MeetingDecisionResult(booking, true, emailed);
    }

    private static bool IsPast(MeetingBooking b) =>
        DateTimeOffset.TryParse(MeetingCalendar.StartsAt(b.Date, b.Time), out var starts) && starts < DateTimeOffset.UtcNow;

    public Task<MeetingBooking?> FindBookingAsync(string id, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(id) ? Task.FromResult<MeetingBooking?>(null) : _store.GetBookingAsync(id.Trim(), ct);

    public async Task<(MeetingBooking Booking, string? Refusal)?> AssignHostAsync(string id, string hostId, CancellationToken ct = default)
    {
        // Under the gate a request is saved under: the check that the host is
        // free and the save are one step, so a request arriving at the same
        // moment cannot be given to them for the same time.
        await _bookingGate.WaitAsync(ct);
        try
        {
            var booking = await _store.GetBookingAsync(id, ct);
            if (booking is null) return null;
            var host = (await ActiveHostsAsync(ct)).FirstOrDefault(h => h.Id == hostId);
            if (host is null) return (booking, "unknown_host");
            if (!booking.HoldsSlot()) return (booking, "closed");
            if (booking.HostId == host.Id) return (booking, null);

            var settings = await _store.GetSettingsAsync(ct);
            if (MeetingCalendar.HostIsBusy(booking, host.Id, settings, await _store.ListBookingsAsync(ct)))
                return (booking, "host_busy");

            var saved = await _store.UpdateBookingAsync(id, b =>
            {
                b.HostId = host.Id;
                b.HostName = host.Name;
                return true;
            }, ct);
            if (saved is null) return null;
            return (saved, null);
        }
        finally
        {
            _bookingGate.Release();
        }
    }

    public async Task<WhoCouldTake> CouldTakeAsync(CancellationToken ct = default)
    {
        var calendar = await ReadCalendarAsync(ct);
        return booking =>
        {
            if (!MeetingCalendar.TryParseDate(booking.Date, out var date) || !MeetingCalendar.TryParseTime(booking.Time, out var time)) return new();
            var (start, end) = (MeetingCalendar.FormatTime(time), MeetingCalendar.FormatTime(time.AddMinutes(booking.DurationMinutes)));
            var day = calendar.Plan(new[] { date })[0].Team.ToDictionary(p => p.Id);
            return calendar.Hosts.Select(host =>
            {
                var there = day[host.Id];
                return (host,
                    MeetingCalendar.HostIsBusy(booking, host.Id, calendar.Settings, calendar.Bookings[booking.Date]) ? "has another meeting too close to it"
                    : !there.There ? "is away that day"
                    // Times as "HH:mm" sort as they read.
                    : string.CompareOrdinal(start, there.From) < 0 || string.CompareOrdinal(end, there.To) > 0 ? $"is there only from {there.From} to {there.To}"
                    : !host.MeetingTypes.Contains(MeetingKinds.Of(booking.MeetingType)) ? "does not meet this way"
                    : null);
            }).ToList();
        };
    }

    /// <summary>The notification addresses, with the host's own added (once) when the booking has one.</summary>
    private async Task<List<string>> WithHostAsync(List<string> notify, string hostId)
    {
        if (string.IsNullOrEmpty(hostId)) return notify;
        try
        {
            var admin = await _admins.GetByIdAsync(hostId);
            var email = (admin?.Email ?? "").Trim();
            if (admin is null || !admin.IsActive() || !MeetingRules.IsEmail(email)) return notify;
            return notify.Contains(email, StringComparer.OrdinalIgnoreCase) ? notify : notify.Append(email).ToList();
        }
        catch (Exception ex)
        {
            // The request is saved: a failed lookup must not fail it. The team's
            // own addresses are still told.
            _logger.LogWarning("meetings.host.lookup_failed host={Host} error={Error}", hostId, ex.GetType().Name);
            return notify;
        }
    }

    public async Task<MeetingDecisionResult?> CancelAsync(string id, string by, CancellationToken ct = default)
    {
        MeetingBooking? booking;
        string? refusal = null;
        await _bookingGate.WaitAsync(ct);
        try
        {
            booking = await _store.UpdateBookingAsync(id, b =>
            {
                // Only a confirmed meeting is cancelled; a request is declined instead,
                // which tells the person something else. One that took place stays:
                // its guest would be told that it will not.
                refusal = b.IsRequested() ? "not_confirmed" : !b.IsBooked() ? "already_cancelled" : IsPast(b) ? "past" : null;
                if (refusal is not null) return false;
                b.Status = MeetingStatuses.Cancelled;
                b.CancelledAt = DateTime.UtcNow.ToString("o");
                b.CancelledBy = by;
                // A new event for the CRM: it gets its own attempts, even if an
                // earlier post was refused.
                b.CrmHalted = false;
                b.CrmFailedRounds = 0;
                b.CrmNextAttemptAt = "";
                return true;
            }, ct);
        }
        finally
        {
            _bookingGate.Release();
        }
        if (booking is null) return null;
        if (refusal is not null) return new MeetingDecisionResult(booking, false, false, refusal);

        _logger.LogInformation("meetings.cancelled booking={Booking}", booking.Id);
        _crm.Enqueue(booking.Id);
        return new MeetingDecisionResult(booking, true, await _emails.SendCancellationAsync(booking, CancellationToken.None));
    }

    public async Task<(List<MeetingCalendar.DayPlan> Before, List<MeetingCalendar.DayPlan> After)> SetDaysAsync(
        IReadOnlyList<DateOnly> dates, string? status, IReadOnlyList<MeetingHost> people, bool save, CancellationToken ct = default)
    {
        var calendar = await ReadCalendarAsync(ct);
        var overrides = new Dictionary<string, MeetingDayOverride>(calendar.Overrides);
        foreach (var date in status is null ? Array.Empty<DateOnly>() : dates)
        {
            var key = MeetingCalendar.FormatDate(date);
            var weekday = calendar.Settings.Weekdays.First(w => w.Day == MeetingCalendar.IsoDay(date));
            // The same as the weekday rule needs no override: dropping it keeps the
            // date following its weekday if the weekly hours change later.
            if (status == "default" || status == (weekday.Open ? "open" : "closed")) overrides.Remove(key);
            else overrides[key] = new MeetingDayOverride { Id = key, Status = status!, UpdatedAt = DateTime.UtcNow.ToString("o") };
        }
        var others = (await _store.ListHostsAsync(ct)).Where(h => people.All(p => p.Id != h.Id));
        var changed = calendar with { Overrides = overrides, Hosts = await ActiveAsync(others.Concat(people), ct) };
        var (before, after) = (calendar.Plan(dates), changed.Plan(dates));
        if (!save) return (before, after);

        // From here to the end, also when the caller goes away: half of the dates
        // set would be worse than none.
        foreach (var key in dates.Select(MeetingCalendar.FormatDate))
        {
            var day = overrides.GetValueOrDefault(key);
            if (day?.Status == calendar.Overrides.GetValueOrDefault(key)?.Status) continue;
            if (day is null) await _store.DeleteDayOverrideAsync(key, CancellationToken.None);
            else await _store.SaveDayOverrideAsync(day, CancellationToken.None);
        }
        foreach (var host in people) await _store.SaveHostAsync(host, CancellationToken.None);
        return (before, after);
    }

    public async Task SendBookingLinkAsync(string email, string language, CancellationToken ct = default)
    {
        try
        {
            // An active member, else a waitlist applicant the team has not
            // declined (the newest, when the address applied more than once).
            string? id = null, kind = null, address = "", first = "", last = "", lang = "";
            if (await _members.GetByEmailAsync(email, ct) is { } member
                && string.Equals(member.Status, "active", StringComparison.OrdinalIgnoreCase))
            {
                (id, kind, address, first, last, lang) = (member.Id, "member", member.Email, member.FirstName, member.LastName, member.PreferredLanguage);
            }
            else if ((await _applicants.ListByEmailAsync(email, ct))
                     .FirstOrDefault(a => !string.Equals(a.Status, "declined", StringComparison.OrdinalIgnoreCase)) is { } applicant)
            {
                (id, kind, address, first, last, lang) = (applicant.Id, "applicant", applicant.Email, applicant.FirstName, applicant.LastName, applicant.PreferredLanguage);
            }
            if (id is null)
            {
                _logger.LogInformation("meetings.link.not_found");
                return;
            }

            await EmailLinkAsync(kind!, id, address.Trim(), first, last, EmailTranslations.NormalizeLang(string.IsNullOrWhiteSpace(lang) ? language : lang), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("meetings.link.failed error={Error}", ex.GetType().Name);
        }
    }

    /// <summary>Whether it was sent.</summary>
    private async Task<bool> EmailLinkAsync(string kind, string id, string email, string first, string last, string lang, CancellationToken ct)
    {
        if (_links.Create(email, first, last) is not { } token)
        {
            _logger.LogWarning("meetings.link.unavailable {Kind}={Id}", kind, id);
            return false;
        }
        var sent = await _emails.SendBookingLinkAsync(email, first, lang, LinkUrl(token, lang), ct);
        _logger.LogInformation("meetings.link.issued {Kind}={Id} lang={Lang} emailed={Emailed}", kind, id, lang, sent);
        return sent;
    }

    public async Task<BookingLinkSent> SendBookingLinkToAsync(string kind, string id, CancellationToken ct = default)
    {
        static Refusal Not(string errorType, string message, int status = StatusCodes.Status409Conflict) => new(errorType, message, status);

        // The same people as when they ask for it themselves on the booking page.
        string first, last, email, lang;
        if (kind == "member")
        {
            var member = await _members.GetByIdAsync(id, ct) ?? throw Not("not_found", "There is no such member.", StatusCodes.Status404NotFound);
            (first, last, email, lang) = (member.FirstName, member.LastName, member.Email.Trim(), member.PreferredLanguage);
            if (!string.Equals(member.Status, "active", StringComparison.OrdinalIgnoreCase)) throw Not("not_active", $"The account of {first} {last} is not active.");
        }
        else
        {
            var applicant = await _applicants.GetByIdAsync(id, ct) ?? throw Not("not_found", "There is no such entry on the waitlist.", StatusCodes.Status404NotFound);
            (first, last, email, lang) = (applicant.FirstName, applicant.LastName, applicant.Email.Trim(), applicant.PreferredLanguage);
            if (string.Equals(applicant.Status, "declined", StringComparison.OrdinalIgnoreCase)) throw Not("declined", $"{first} {last} was declined on the waitlist.");
        }
        if (!MeetingRules.IsEmail(email)) throw Not("no_email", $"There is no email address for {first} {last}.");
        if (!_links.IsAvailable) throw Not("links_unavailable", "This site cannot make booking links at the moment.");
        if (!_emails.IsConfigured) throw Not("email_not_configured", "This site cannot send emails at the moment.");

        var now = DateTime.UtcNow;
        lock (_linksSent)
        {
            if (_linksSent.TryGetValue(email, out var before) && now - before < TimeSpan.FromDays(1))
                throw Not("sent_already", $"{first} {last} was sent a booking link less than a day ago. It still works.");
            _linksSent[email] = now;
        }

        // From here on it is sent, also when the caller hangs up.
        lang = EmailTranslations.NormalizeLang(lang);
        var sent = await EmailLinkAsync(kind, id, email, first, last, lang, CancellationToken.None);
        if (!sent) lock (_linksSent) _linksSent.Remove(email);
        return new BookingLinkSent(id, $"{first} {last}".Trim(), email, lang, sent, sent ? MeetingCalendar.FormatDate(MeetingCalendar.TodayInZurich(now + MeetingLinkTokenService.Lifetime)) : null);
    }

    public async Task<(string Token, string Url)?> WaitlistBookingLinkAsync(string email, string firstName, string lastName, string language, CancellationToken ct = default)
    {
        if (!(await _store.GetSettingsAsync(ct)).WaitlistRequired) return null;
        var token = _links.Create(email, firstName, lastName);
        return token is null ? null : (token, LinkUrl(token, EmailTranslations.NormalizeLang(language)));
    }

    /// <summary>The booking page in this language, carrying the link token.</summary>
    private string LinkUrl(string token, string lang) =>
        _site.Page($"{MeetingLinkTokenService.PagePath(lang)}?link={Uri.EscapeDataString(token)}");
}
