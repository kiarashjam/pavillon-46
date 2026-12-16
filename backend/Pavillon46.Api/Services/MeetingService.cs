using Microsoft.Extensions.Options;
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
    /// is no such booking.
    /// </summary>
    Task<MeetingDecisionResult?> DecideAsync(string id, bool approve, CancellationToken ct = default);

    /// <summary>The booking with this id, as stored; null when there is none.</summary>
    Task<MeetingBooking?> FindBookingAsync(string id, CancellationToken ct = default);

    /// <summary>Cancels a confirmed meeting, frees its slot, emails the person and tells the CRM. Null when there is no such booking.</summary>
    Task<(MeetingBooking Booking, bool Emailed)?> CancelAsync(string id, CancellationToken ct = default);

    /// <summary>Sets a date's status ("open", "full", "closed", or "default" to follow its weekday again).</summary>
    Task SetDayAsync(DateOnly date, string status, CancellationToken ct = default);

    /// <summary>
    /// "Already on the waitlist? Get your booking link": emails one to a waitlist
    /// applicant or an active member, in their language, and to nobody else.
    /// Never throws, and its outcome is not returned: the caller answers the same
    /// whoever the address belongs to.
    /// </summary>
    Task SendBookingLinkAsync(string email, string language, CancellationToken ct = default);

    /// <summary>
    /// The booking link for someone who has just joined the waitlist, while the
    /// meeting settings ask for the waitlist first; null otherwise, or when links
    /// cannot be signed.
    /// </summary>
    Task<(string Token, string Url)?> WaitlistBookingLinkAsync(string email, string firstName, string lastName, string language, CancellationToken ct = default);
}

public sealed record MeetingBookingResult(
    MeetingBooking? Booking,
    // 400 for invalid input, 403 when the waitlist comes first and there is no
    // invitation or booking link, 409 when the slot is not (or no longer) free.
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
    private readonly SiteOptions _site;
    private readonly ILogger<MeetingService> _logger;
    private readonly SemaphoreSlim _bookingGate = new(1, 1);

    public MeetingService(
        IMeetingStore store,
        IMeetingInviteService invites,
        IMeetingLinkTokenService links,
        IMeetingEmailService emails,
        IMeetingCrmNotifier crm,
        IMemberStore members,
        IApplicantStore applicants,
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
        _site = site.Value;
        _logger = logger;
    }

    public async Task<(MeetingSettings Settings, List<MeetingCalendar.DayPlan> Days)> PlanAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var settings = await _store.GetSettingsAsync(ct);
        var overrides = (await _store.ListDayOverridesAsync(ct))
            .Where(o => !string.IsNullOrEmpty(o.Id))
            .GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.Last());
        var bookings = (await _store.ListBookingsAsync(ct)).Where(b => b.HoldsSlot()).ToLookup(b => b.Date);
        var now = DateTime.UtcNow;

        var days = new List<MeetingCalendar.DayPlan>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var key = MeetingCalendar.FormatDate(d);
            days.Add(MeetingCalendar.PlanDay(d, settings, overrides.GetValueOrDefault(key), bookings[key], now));
        }
        return (settings, days);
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

        _logger.LogInformation("meetings.requested booking={Booking} date={Date} time={Time} type={Type} invitation={Invitation} link={Link}",
            booking.Id, booking.Date, booking.Time, booking.MeetingType, booking.FromInvitation(), booking.ViaBookingLink);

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

    public async Task<MeetingDecisionResult?> DecideAsync(string id, bool approve, CancellationToken ct = default)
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
            if (approve && DateTimeOffset.TryParse(MeetingCalendar.StartsAt(b.Date, b.Time), out var starts) && starts < DateTimeOffset.UtcNow)
            {
                refusal = "past";
                return false;
            }
            b.Status = wanted;
            b.DecidedAt = DateTime.UtcNow.ToString("o");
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

    public Task<MeetingBooking?> FindBookingAsync(string id, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(id) ? Task.FromResult<MeetingBooking?>(null) : _store.GetBookingAsync(id.Trim(), ct);

    public async Task<(MeetingBooking Booking, bool Emailed)?> CancelAsync(string id, CancellationToken ct = default)
    {
        MeetingBooking? booking;
        var changed = false;
        await _bookingGate.WaitAsync(ct);
        try
        {
            booking = await _store.UpdateBookingAsync(id, b =>
            {
                if (!b.IsBooked()) return false;
                b.Status = MeetingStatuses.Cancelled;
                b.CancelledAt = DateTime.UtcNow.ToString("o");
                // A new event for the CRM: it gets its own attempts, even if an
                // earlier post was refused.
                b.CrmHalted = false;
                b.CrmFailedRounds = 0;
                b.CrmNextAttemptAt = "";
                changed = true;
                return true;
            }, ct);
        }
        finally
        {
            _bookingGate.Release();
        }
        if (booking is null) return null;
        if (!changed) return (booking, false);

        _logger.LogInformation("meetings.cancelled booking={Booking}", booking.Id);
        _crm.Enqueue(booking.Id);
        var emailed = await _emails.SendCancellationAsync(booking, CancellationToken.None);
        return (booking, emailed);
    }

    public async Task SetDayAsync(DateOnly date, string status, CancellationToken ct = default)
    {
        var settings = await _store.GetSettingsAsync(ct);
        var weekday = settings.Weekdays.First(w => w.Day == MeetingCalendar.IsoDay(date));
        var key = MeetingCalendar.FormatDate(date);
        // The same as the weekday rule needs no override: dropping it keeps the
        // date following its weekday if the weekly hours change later.
        if (status == "default" || status == (weekday.Open ? "open" : "closed"))
        {
            await _store.DeleteDayOverrideAsync(key, ct);
            return;
        }
        await _store.SaveDayOverrideAsync(new MeetingDayOverride
        {
            Id = key,
            Status = status,
            UpdatedAt = DateTime.UtcNow.ToString("o"),
        }, ct);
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

            lang = EmailTranslations.NormalizeLang(string.IsNullOrWhiteSpace(lang) ? language : lang);
            var token = _links.Create(address.Trim(), first, last);
            if (token is null)
            {
                _logger.LogWarning("meetings.link.unavailable {Kind}={Id}", kind, id);
                return;
            }
            var sent = await _emails.SendBookingLinkAsync(address.Trim(), first, lang, LinkUrl(token, lang), ct);
            _logger.LogInformation("meetings.link.issued {Kind}={Id} lang={Lang} emailed={Emailed}", kind, id, lang, sent);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("meetings.link.failed error={Error}", ex.GetType().Name);
        }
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
