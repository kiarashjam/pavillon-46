using Microsoft.AspNetCore.Mvc;
using Pavillon46.Api.Assistant;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

/// <summary>
/// The admin console's Meetings section: weekly hours and booking rules, which
/// dates are open, full or closed, who of the team takes meetings and when,
/// and the bookings — the requests waiting for an answer (approve or decline,
/// as in CadenceE) and the meetings confirmed.
/// </summary>
[ApiController]
[Route("api/admin/meetings")]
[AdminAuthorize]
public class AdminMeetingsController : ControllerBase
{
    private const int MaxNotifyEmails = 10;
    // People named in one "set this date" request: far above any team's size.
    private const int MaxDayHosts = 50;
    // Two months in one request.
    private const int MaxSetDays = 62;

    private readonly IMeetingService _meetings;
    private readonly IMeetingStore _store;
    private readonly IMeetingCrmNotifier _crm;
    private readonly IMeetingLinkTokenService _links;
    private readonly IMeetingEmailService _emails;
    private readonly IAdminStore _admins;
    private readonly ILogger<AdminMeetingsController> _logger;

    public AdminMeetingsController(IMeetingService meetings, IMeetingStore store, IMeetingCrmNotifier crm, IMeetingLinkTokenService links, IMeetingEmailService emails, IAdminStore admins, ILogger<AdminMeetingsController> logger)
    {
        _meetings = meetings;
        _store = store;
        _crm = crm;
        _links = links;
        _emails = emails;
        _admins = admins;
        _logger = logger;
    }

    private MeetingBookingDto BookingDto(MeetingBooking b)
    {
        var dto = MeetingBookingDto.From(b, MeetingCalendar.StartsAt(b.Date, b.Time), _crm.Describe(b));
        // Claude needs neither the CRM's ids nor its error texts: crm.pending says what matters.
        return HttpContext.GetAssistant() is null ? dto : dto with { CrmLeadId = "", CrmOrganizationId = "", Code = "", Crm = dto.Crm with { LastError = null } };
    }

    private object SettingsDto(MeetingSettings s) => new
    {
        timeZone = MeetingCalendar.TimeZoneId,
        slotMinutes = s.SlotMinutes,
        weekdays = s.Weekdays.Select(w => new { day = w.Day, open = w.Open, from = w.From, to = w.To }),
        minNoticeHours = s.MinNoticeHours,
        horizonDays = s.HorizonDays,
        // The team's own addresses are nothing for Claude.
        notifyEmails = HttpContext.GetAssistant() is null ? s.NotifyEmails : null,
        waitlistRequired = s.WaitlistRequired,
        meetingTypes = s.MeetingTypes,
        // One per way to meet, in the page's order.
        buffers = s.Buffers.Select(b => new { type = b.Type, before = b.Before, after = b.After }),
        // False when this site cannot sign booking links (no usable secret,
        // outside Development): with the waitlist first, only CadenceE
        // invitations could book. Admin-only: /health must not say it.
        bookingLinksAvailable = _links.IsAvailable,
        // False: no guest is told of an answer, and no test of a newsletter goes out.
        sendsEmails = _emails.IsConfigured,
        // False: the CRM is told of no answer either, only of a new lead.
        tellsCrm = _crm.IsConfigured,
        updatedAt = string.IsNullOrEmpty(s.UpdatedAt) ? null : s.UpdatedAt,
    };

    private static object DayDto(MeetingCalendar.DayPlan d, bool takers = false) => new
    {
        date = MeetingCalendar.FormatDate(d.Date),
        status = d.Status,
        configured = d.Configured,
        source = d.Source,
        weekdayOpen = d.WeekdayOpen,
        from = d.From,
        to = d.To,
        slots = d.SlotCount,
        free = d.FreeSlots.Count,
        bookings = d.Bookings,
        // Who of the team has hours that date (1 when nobody is set up as a
        // host): 0 on an open day is why the page shows it closed.
        people = d.People,
        // Each person who takes meetings, that date: there or away, on which
        // hours, their usual week or set for this date. The team's own
        // calendar shows who; no public answer does.
        hosts = d.Team.Select(p => new
        {
            id = p.Id,
            name = p.Name,
            there = p.There,
            from = p.From,
            to = p.To,
            apart = p.Apart,
            usualThere = p.UsualThere,
            usualFrom = p.UsualFrom,
            usualTo = p.UsualTo,
            // Which of the ways on offer they meet: not everybody takes every one.
            meetingTypes = p.Kinds,
            covers = p.Covers,
        }),
        // For each free time and each way to meet, the ids of those who could
        // take it. Only for who asks: for three months it is long.
        takers = takers ? d.Takers : null,
    };

    private static object HostDto(Admin admin, MeetingHost? host, IReadOnlyList<string> offered) => new
    {
        id = admin.Id,
        name = MeetingService.HostName(admin),
        // Set up: this person has saved their availability at least once.
        saved = host is not null,
        active = host?.Active ?? false,
        weekdays = (host?.Weekdays ?? MeetingWeekday.Defaults()).Select(w => new { day = w.Day, open = w.Open, from = w.From, to = w.To }),
        // Someone new starts with every way the page offers.
        meetingTypes = host?.MeetingTypes ?? offered.ToList(),
        days = (host?.Days ?? new()).Select(d => new { date = d.Date, available = d.Available, from = d.From, to = d.To }),
        updatedAt = string.IsNullOrEmpty(host?.UpdatedAt) ? null : host!.UpdatedAt,
    };

    private static object Error(string message, string errorType) => new { message, errorType };

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(CancellationToken ct) =>
        Ok(SettingsDto(await _store.GetSettingsAsync(ct)));

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] MeetingSettingsRequest? body, CancellationToken ct)
    {
        if (body is null) return BadRequest(Error("Invalid request body.", "invalid_settings"));
        var settings = await _store.GetSettingsAsync(ct);

        if (body.SlotMinutes is { } slot)
        {
            if (slot < MeetingCalendar.MinSlotMinutes || slot > MeetingCalendar.MaxSlotMinutes || slot % 5 != 0)
                return BadRequest(Error($"Slot length must be {MeetingCalendar.MinSlotMinutes}–{MeetingCalendar.MaxSlotMinutes} minutes, in steps of 5.", "invalid_settings"));
            settings.SlotMinutes = slot;
        }
        if (body.MinNoticeHours is { } notice)
        {
            if (notice < 0 || notice > MeetingCalendar.MaxNoticeHours)
                return BadRequest(Error($"Minimum notice must be 0–{MeetingCalendar.MaxNoticeHours} hours.", "invalid_settings"));
            settings.MinNoticeHours = notice;
        }
        if (body.HorizonDays is { } horizon)
        {
            if (horizon < MeetingCalendar.MinHorizonDays || horizon > MeetingCalendar.MaxHorizonDays)
                return BadRequest(Error($"Booking horizon must be {MeetingCalendar.MinHorizonDays}–{MeetingCalendar.MaxHorizonDays} days.", "invalid_settings"));
            settings.HorizonDays = horizon;
        }
        if (body.Weekdays is { } weekdays)
        {
            var next = new List<MeetingWeekday>();
            foreach (var w in weekdays)
            {
                if (w is null || w.Day is < 1 or > 7)
                    return BadRequest(Error("Each weekday needs a day from 1 (Monday) to 7 (Sunday).", "invalid_settings"));
                if (!MeetingCalendar.TryParseTime(w.From, out var from) || !MeetingCalendar.TryParseTime(w.To, out var to) || to <= from)
                    return BadRequest(Error("Each weekday needs hours as HH:mm, the end after the start.", "invalid_settings"));
                next.Add(new MeetingWeekday { Day = w.Day, Open = w.Open, From = MeetingCalendar.FormatTime(from), To = MeetingCalendar.FormatTime(to) });
            }
            if (next.Select(w => w.Day).Distinct().Count() != next.Count)
                return BadRequest(Error("Each weekday may appear once.", "invalid_settings"));
            // Days left out keep their current rule.
            settings.Weekdays = settings.Weekdays.Select(w => next.FirstOrDefault(n => n.Day == w.Day) ?? w).ToList();
        }
        if (body.NotifyEmails is { } emails)
        {
            var clean = emails.Select(e => (e ?? "").Trim()).Where(e => e.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (clean.Count > MaxNotifyEmails)
                return BadRequest(Error($"At most {MaxNotifyEmails} notification addresses.", "invalid_settings"));
            if (clean.FirstOrDefault(e => !MeetingRules.IsEmail(e)) is { } bad)
                return BadRequest(Error($"\"{bad}\" is not a valid email address.", "invalid_settings"));
            settings.NotifyEmails = clean;
        }
        if (body.WaitlistRequired is { } waitlist)
        {
            settings.WaitlistRequired = waitlist;
        }
        if (body.MeetingTypes is { } kinds)
        {
            var clean = kinds.Select(k => (k ?? "").Trim().ToLowerInvariant()).Distinct().ToList();
            if (clean.Count == 0)
                return BadRequest(Error("Offer at least one way to meet.", "invalid_settings"));
            if (clean.FirstOrDefault(k => !MeetingKinds.IsKind(k)) is { } bad)
                return BadRequest(Error($"\"{bad}\" is not a way to meet: use {string.Join(", ", MeetingKinds.All)}.", "invalid_settings"));
            settings.MeetingTypes = clean;
        }

        if (body.Buffers is { } buffers)
        {
            foreach (var b in buffers)
            {
                var type = (b?.Type ?? "").Trim().ToLowerInvariant();
                if (b is null || !MeetingKinds.IsKind(type))
                    return BadRequest(Error($"Each buffer names a way to meet: use {string.Join(", ", MeetingKinds.All)}.", "invalid_settings"));
                if (b.Before < 0 || b.Before > MeetingBuffer.MaxMinutes || b.After < 0 || b.After > MeetingBuffer.MaxMinutes || b.Before % 5 != 0 || b.After % 5 != 0)
                    return BadRequest(Error($"A buffer is 0–{MeetingBuffer.MaxMinutes} minutes, in steps of 5.", "invalid_settings"));
            }
            // Ways left out keep their current buffer.
            var sent = buffers.GroupBy(b => b.Type!.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Last());
            settings.Buffers = settings.Buffers
                .Select(b => sent.TryGetValue(b.Type, out var n) ? new MeetingBuffer { Type = b.Type, Before = n.Before, After = n.After } : b)
                .ToList();
        }

        settings.UpdatedAt = DateTime.UtcNow.ToString("o");
        await _store.SaveSettingsAsync(settings, ct);
        _logger.LogInformation("meetings.settings.saved waitlist={Waitlist} types={Types} by={Admin}",
            settings.WaitlistRequired, string.Join(",", settings.MeetingTypes), HttpContext.GetAdmin()?.MemberId);
        return Ok(SettingsDto(await _store.GetSettingsAsync(ct)));
    }

    /// <summary>
    /// Every active admin, with their availability: who takes meetings, on
    /// which hours, which ways, and the dates they set apart. <c>me</c> is the
    /// caller, so the console opens on their own.
    /// </summary>
    [HttpGet("hosts")]
    public async Task<IActionResult> ListHosts(CancellationToken ct)
    {
        var settings = await _store.GetSettingsAsync(ct);
        var hosts = (await _store.ListHostsAsync(ct)).ToDictionary(h => h.Id, StringComparer.Ordinal);
        var admins = (await _admins.ListAsync(ct)).Where(a => a.IsActive())
            .OrderBy(a => MeetingService.HostName(a), StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(new
        {
            me = HttpContext.GetAdmin()?.MemberId,
            meetingTypes = settings.MeetingTypes,
            hosts = admins.Select(a => HostDto(a, hosts.GetValueOrDefault(a.Id), settings.MeetingTypes)),
        });
    }

    /// <summary>
    /// Saves one person's availability. Any admin may set anyone's: the team is
    /// small, and someone has to be able to set it up for a colleague.
    /// </summary>
    [HttpPut("hosts/{id}")]
    public async Task<IActionResult> SaveHost(string id, [FromBody] MeetingHostRequest? body, CancellationToken ct)
    {
        await CalendarGate.WaitAsync(ct);
        try
        {
            return await SaveHostAsync(id, body, ct);
        }
        finally
        {
            CalendarGate.Release();
        }
    }

    private async Task<IActionResult> SaveHostAsync(string id, MeetingHostRequest? body, CancellationToken ct)
    {
        if (body is null) return BadRequest(Error("Invalid request body.", "invalid_host"));
        var admin = await _admins.GetByIdAsync(id, ct);
        if (admin is null || !admin.IsActive()) return NotFound(Error("No such admin.", "not_found"));

        var settings = await _store.GetSettingsAsync(ct);
        var host = (await _store.ListHostsAsync(ct)).FirstOrDefault(h => h.Id == admin.Id)
            ?? new MeetingHost { Id = admin.Id, Active = false, MeetingTypes = settings.MeetingTypes.ToList() };
        host.Name = MeetingService.HostName(admin);

        if (body.Active is { } active) host.Active = active;
        if (body.Weekdays is { } weekdays)
        {
            var next = new List<MeetingWeekday>();
            foreach (var w in weekdays)
            {
                if (w is null || w.Day is < 1 or > 7)
                    return BadRequest(Error("Each weekday needs a day from 1 (Monday) to 7 (Sunday).", "invalid_host"));
                if (!MeetingCalendar.TryParseTime(w.From, out var from) || !MeetingCalendar.TryParseTime(w.To, out var to) || to <= from)
                    return BadRequest(Error("Each weekday needs hours as HH:mm, the end after the start.", "invalid_host"));
                next.Add(new MeetingWeekday { Day = w.Day, Open = w.Open, From = MeetingCalendar.FormatTime(from), To = MeetingCalendar.FormatTime(to) });
            }
            if (next.Select(w => w.Day).Distinct().Count() != next.Count)
                return BadRequest(Error("Each weekday may appear once.", "invalid_host"));
            host.Weekdays = host.Weekdays.Select(w => next.FirstOrDefault(n => n.Day == w.Day) ?? w).ToList();
        }
        if (body.MeetingTypes is { } kinds)
        {
            var clean = kinds.Select(k => (k ?? "").Trim().ToLowerInvariant()).Distinct().ToList();
            if (clean.FirstOrDefault(k => !MeetingKinds.IsKind(k)) is { } bad)
                return BadRequest(Error($"\"{bad}\" is not a way to meet: use {string.Join(", ", MeetingKinds.All)}.", "invalid_host"));
            host.MeetingTypes = clean;
        }
        if (body.Days is { } days)
        {
            if (days.Count > MeetingHost.MaxDays)
                return BadRequest(Error($"At most {MeetingHost.MaxDays} dates set apart.", "invalid_host"));
            var next = new List<MeetingHostDay>();
            foreach (var d in days)
            {
                if (d is null || !MeetingCalendar.TryParseDate(d.Date, out var date))
                    return BadRequest(Error("Each date set apart must be yyyy-MM-dd.", "invalid_host"));
                if (!d.Available)
                {
                    next.Add(new MeetingHostDay { Date = MeetingCalendar.FormatDate(date), Available = false });
                    continue;
                }
                if (!MeetingCalendar.TryParseTime(d.From, out var from) || !MeetingCalendar.TryParseTime(d.To, out var to) || to <= from)
                    return BadRequest(Error("A date someone is there needs hours as HH:mm, the end after the start.", "invalid_host"));
                next.Add(new MeetingHostDay { Date = MeetingCalendar.FormatDate(date), Available = true, From = MeetingCalendar.FormatTime(from), To = MeetingCalendar.FormatTime(to) });
            }
            if (next.Select(d => d.Date).Distinct().Count() != next.Count)
                return BadRequest(Error("Each date may be set apart once.", "invalid_host"));
            host.Days = next;
        }

        host.UpdatedAt = DateTime.UtcNow.ToString("o");
        await _store.SaveHostAsync(host, ct);
        _logger.LogInformation("meetings.host.saved host={Host} active={Active} types={Types} days={Days} by={Admin}",
            host.Id, host.Active, string.Join(",", host.MeetingTypes), host.Days.Count, HttpContext.GetAdmin()?.MemberId);
        var saved = (await _store.ListHostsAsync(ct)).FirstOrDefault(h => h.Id == admin.Id);
        return Ok(HostDto(admin, saved, settings.MeetingTypes));
    }

    [HttpGet("days")]
    public async Task<IActionResult> ListDays([FromQuery] string? from, [FromQuery] string? to, [FromQuery] bool takers, CancellationToken ct)
    {
        if (!MeetingsController.TryRange(from, to, out var start, out var end))
            return BadRequest(Error($"Give from and to as yyyy-MM-dd, at most {MeetingsController.MaxRangeDays} days apart.", "invalid_range"));

        var (settings, days) = await _meetings.PlanAsync(start, end, ct);
        var today = MeetingCalendar.TodayInZurich(DateTime.UtcNow);
        return Ok(new
        {
            timeZone = MeetingCalendar.TimeZoneId,
            today = MeetingCalendar.FormatDate(today),
            lastDate = MeetingCalendar.FormatDate(today.AddDays(settings.HorizonDays)),
            days = days.Select(d => DayDto(d, takers)),
        });
    }

    /// <summary>
    /// Sets one date: its status (open, full, closed, or <c>default</c> for its
    /// weekday's rule again), who of the team is there that date and on which
    /// hours, or both. Everything is checked before anything is saved. Any
    /// admin may set anyone's date, as with their usual week.
    /// </summary>
    [HttpPut("days/{date}")]
    public async Task<IActionResult> SetDay(string date, [FromBody] MeetingDayRequest? body, CancellationToken ct)
    {
        if (!MeetingCalendar.TryParseDate(date, out var day))
            return BadRequest(Error("The date must be yyyy-MM-dd.", "invalid_date"));
        return await ChangeDaysAsync(new[] { day }, body?.Status, body?.Hosts, save: true, (_, after, _) => Task.FromResult(DayDto(after[0])), ct);
    }

    /// <summary>The same for many dates at once, answered with each as it was and as it is now. Made for Claude.</summary>
    [HttpPut("days")]
    public Task<IActionResult> SetDays([FromBody] MeetingDaysRequest body, CancellationToken ct) => DaysAsync(body, save: true, ct);

    /// <summary>What <see cref="SetDays"/> would do, to show it before somebody says yes. Nothing is saved.</summary>
    [HttpPost("days/preview")]
    public Task<IActionResult> PreviewDays([FromBody] MeetingDaysRequest body, CancellationToken ct) => DaysAsync(body, save: false, ct);

    private async Task<IActionResult> DaysAsync(MeetingDaysRequest body, bool save, CancellationToken ct)
    {
        var today = MeetingCalendar.TodayInZurich(DateTime.UtcNow);
        if (!MeetingsController.TryRange(body.From, body.To ?? body.From, out var start, out var end) || end.DayNumber - start.DayNumber >= MaxSetDays || end > today.AddYears(1))
            return BadRequest(Error($"Give from and to as yyyy-MM-dd, at most {MaxSetDays} days, and at most a year ahead.", "invalid_range"));
        if (start < today) return BadRequest(Error("The first date has passed.", "past"));
        var weekdays = body.Weekdays is { Count: > 0 } some ? some : Enumerable.Range(1, 7).ToList();
        var dates = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(start.AddDays).Where(d => weekdays.Contains(MeetingCalendar.IsoDay(d))).ToList();
        if (dates.Count == 0 || weekdays.Any(d => d is < 1 or > 7))
            return BadRequest(Error("Weekdays are numbers from 1 (Monday) to 7 (Sunday), and one of them must be in these dates.", "invalid_weekdays"));

        return await ChangeDaysAsync(dates, body.Status, body.Hosts, save, async (before, after, people) =>
            CalendarChange.Of(before, after, people, await _store.ListBookingsAsync(ct), await _store.GetSettingsAsync(ct), today), ct);
    }

    // One change of dates or people at a time: a person's dates are one row, which is
    // read, changed and saved whole. In-process, as the lock in MeetingService.
    private static readonly SemaphoreSlim CalendarGate = new(1, 1);

    private async Task<IActionResult> ChangeDaysAsync(
        IReadOnlyList<DateOnly> dates, string? wanted, List<MeetingDayHostRequest>? hosts, bool save,
        Func<List<MeetingCalendar.DayPlan>, List<MeetingCalendar.DayPlan>, List<MeetingHost>, Task<object>> answer, CancellationToken ct)
    {
        var status = (wanted ?? "").Trim().ToLowerInvariant();
        var people = hosts ?? new();
        // The status may be left out only when the request says who is there.
        if (status.Length == 0 ? people.Count == 0 : !MeetingCalendar.IsStatus(status) && status != "default")
            return BadRequest(Error("Status must be open, full, closed or default.", "invalid_status"));

        await CalendarGate.WaitAsync(ct);
        try
        {
            var changed = new List<MeetingHost>();
            if (people.Count > 0 && await ChangePeopleAsync(dates, people, changed, ct) is { } refusal) return refusal;
            var (before, after) = await _meetings.SetDaysAsync(dates, status.Length > 0 ? status : null, changed, save, ct);
            if (save)
                _logger.LogInformation("meetings.day.set date={Date} dates={Dates} status={Status} hosts={Hosts} by={Admin}",
                    MeetingCalendar.FormatDate(dates[0]), dates.Count, status.Length > 0 ? status : "unchanged", changed.Count, HttpContext.GetAdmin()?.MemberId);
            return Ok(await answer(before, after, changed));
        }
        finally
        {
            CalendarGate.Release();
        }
    }

    /// <summary>
    /// Adds the people named to <paramref name="changed"/>, with these dates as the
    /// request says; or returns why not. Nothing is saved here.
    /// </summary>
    private async Task<IActionResult?> ChangePeopleAsync(IReadOnlyList<DateOnly> dates, List<MeetingDayHostRequest> people, List<MeetingHost> changed, CancellationToken ct)
    {
        // A person's dates are kept from today on: one set in the past
        // would be dropped at once, and the console would say "saved".
        if (dates[0] < MeetingCalendar.TodayInZurich(DateTime.UtcNow))
            return BadRequest(Error("That date has passed.", "past"));
        if (people.Count > MaxDayHosts)
            return BadRequest(Error($"At most {MaxDayHosts} people in one request.", "invalid_host"));

        var keys = dates.Select(MeetingCalendar.FormatDate).ToList();
        var settings = await _store.GetSettingsAsync(ct);
        var saved = (await _store.ListHostsAsync(ct)).ToDictionary(h => h.Id, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in people)
        {
            var id = (p?.Id ?? "").Trim();
            if (p is null || id.Length == 0 || !seen.Add(id))
                return BadRequest(Error("Name each person once, by id.", "invalid_host"));
            var admin = await _admins.GetByIdAsync(id, ct);
            if (admin is null || !admin.IsActive()) return NotFound(Error("No such admin.", "not_found"));

            var mode = (p.Mode ?? "").Trim().ToLowerInvariant();
            // Their usual week again, and they never set anything: nothing to save.
            if (mode == "usual" && !saved.ContainsKey(admin.Id)) continue;
            var host = saved.GetValueOrDefault(admin.Id)
                ?? new MeetingHost { Id = admin.Id, Active = false, MeetingTypes = settings.MeetingTypes.ToList() };

            var days = host.Days.Where(d => !keys.Contains(d.Date)).ToList();
            switch (mode)
            {
                case "usual":
                    break;
                case "away":
                    days.AddRange(keys.Select(key => new MeetingHostDay { Date = key, Available = false }));
                    break;
                case "there":
                    if (!MeetingCalendar.TryParseTime(p.From, out var from) || !MeetingCalendar.TryParseTime(p.To, out var to) || to <= from)
                        return BadRequest(Error("Someone who is there needs hours as HH:mm, the end after the start.", "invalid_host"));
                    days.AddRange(keys.Select(key => new MeetingHostDay { Date = key, Available = true, From = MeetingCalendar.FormatTime(from), To = MeetingCalendar.FormatTime(to) }));
                    break;
                default:
                    return BadRequest(Error("For each person say usual, away or there.", "invalid_host"));
            }
            // Saving keeps the soonest MaxDays and would drop the rest unsaid.
            if (days.Count > MeetingHost.MaxDays)
                return BadRequest(Error($"{MeetingService.HostName(admin)} already has {host.Days.Count} dates that differ from the usual week. Change the usual week under Team, or remove some dates there.", "too_many_dates"));
            // A copy: the row read here may be the very one that the store keeps.
            changed.Add(new MeetingHost
            {
                Id = admin.Id,
                Name = MeetingService.HostName(admin),
                Active = host.Active,
                Weekdays = host.Weekdays,
                MeetingTypes = host.MeetingTypes,
                Days = days,
                UpdatedAt = DateTime.UtcNow.ToString("o"),
            });
        }
        return null;
    }

    [HttpGet("bookings")]
    public async Task<IActionResult> ListBookings([FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? status, CancellationToken ct)
    {
        DateOnly? start = null, end = null;
        if (!string.IsNullOrWhiteSpace(from))
        {
            if (!MeetingCalendar.TryParseDate(from, out var f)) return BadRequest(Error("from must be yyyy-MM-dd.", "invalid_range"));
            start = f;
        }
        if (!string.IsNullOrWhiteSpace(to))
        {
            if (!MeetingCalendar.TryParseDate(to, out var t)) return BadRequest(Error("to must be yyyy-MM-dd.", "invalid_range"));
            end = t;
        }
        var wanted = (status ?? "all").Trim().ToLowerInvariant();
        if (wanted != "all" && !MeetingStatuses.IsStatus(wanted))
            return BadRequest(Error("status must be all, requested, booked, declined or cancelled.", "invalid_status"));

        var now = DateTimeOffset.UtcNow;
        var all = await _store.ListBookingsAsync(ct);
        var rows = all
            .Where(b => wanted == "all" || string.Equals(b.Status, wanted, StringComparison.OrdinalIgnoreCase))
            .Select(b => (Booking: b, Date: MeetingCalendar.TryParseDate(b.Date, out var d) ? d : DateOnly.MinValue,
                          StartsAt: MeetingCalendar.StartsAt(b.Date, b.Time)))
            .Where(r => (start is null || r.Date >= start) && (end is null || r.Date <= end))
            .Select(r => (r.Booking, r.StartsAt, Instant: DateTimeOffset.TryParse(r.StartsAt, out var at) ? at : DateTimeOffset.MinValue))
            .ToList();

        // Upcoming first, soonest at the top; then the past, most recent first.
        var upcoming = rows.Where(r => r.Instant >= now).OrderBy(r => r.Instant);
        var past = rows.Where(r => r.Instant < now).OrderByDescending(r => r.Instant);
        var ordered = upcoming.Concat(past).Select(r => BookingDto(r.Booking)).ToList();

        return Ok(new
        {
            bookings = ordered,
            total = ordered.Count,
            upcoming = rows.Count(r => r.Instant >= now && r.Booking.IsBooked()),
            // Requests still to come and waiting for an answer, whatever the
            // filter and the dates asked for: the count behind the console's
            // "requests to answer". (One whose time went by unanswered is
            // listed with the past, and is no longer counted.)
            requested = all.Count(b => b.IsRequested()
                && DateTimeOffset.TryParse(MeetingCalendar.StartsAt(b.Date, b.Time), out var at) && at >= now),
            notInCrm = ordered.Count(b => b.Crm.Pending),
        });
    }

    /// <summary>Approves a request: the meeting is confirmed and the person gets the confirmation email.</summary>
    [HttpPost("bookings/{id}/approve")]
    public Task<IActionResult> Approve(string id, CancellationToken ct) => Decide(id, approve: true, ct);

    /// <summary>Declines a request: its slot is free again and the person is asked to choose another time.</summary>
    [HttpPost("bookings/{id}/decline")]
    public Task<IActionResult> Decline(string id, CancellationToken ct) => Decide(id, approve: false, ct);

    private async Task<IActionResult> Decide(string id, bool approve, CancellationToken ct)
    {
        var result = await _meetings.DecideAsync(id, approve, HttpContext.GetAdmin()!.MemberId, ct);
        if (result is null) return NotFound(Error("Booking not found.", "not_found"));
        if (result.Refusal == "past")
            return Conflict(Error("This meeting's time has passed: it can no longer be approved. Decline it, and the person is asked to choose another time.", "past"));
        if (result.Refusal is not null)
            return Conflict(Error("This request has already been answered.", "not_pending"));
        _logger.LogInformation("meetings.decision booking={Booking} decision={Decision} changed={Changed} by={Admin}",
            result.Booking.Id, approve ? "approved" : "declined", result.Changed, HttpContext.GetAdmin()?.MemberId);
        return Ok(new
        {
            booking = BookingDto(result.Booking),
            // False when the same answer had been given before: its email went out then.
            changed = result.Changed,
            emailed = result.Emailed,
        });
    }

    /// <summary>
    /// Gives a request or a confirmed meeting to another of the team. Nothing is
    /// sent to the guest, who is never told who takes it.
    /// </summary>
    [HttpPost("bookings/{id}/host")]
    public async Task<IActionResult> AssignHost(string id, [FromBody] MeetingAssignHostRequest? body, CancellationToken ct)
    {
        var hostId = (body?.HostId ?? "").Trim();
        if (hostId.Length == 0) return BadRequest(Error("Say who takes it.", "unknown_host"));
        var result = await _meetings.AssignHostAsync(id, hostId, ct);
        if (result is not { } r) return NotFound(Error("Booking not found.", "not_found"));
        if (r.Refusal == "unknown_host")
            return BadRequest(Error("This person does not take meetings: switch them on under Team first.", "unknown_host"));
        if (r.Refusal == "closed")
            return Conflict(Error("This booking was declined or cancelled: nobody takes it.", "closed"));
        if (r.Refusal == "host_busy")
            return Conflict(Error("They have another meeting too close to this one.", "host_busy"));
        _logger.LogInformation("meetings.host.assign booking={Booking} host={Host} by={Admin}", r.Booking.Id, r.Booking.HostId, HttpContext.GetAdmin()?.MemberId);
        return Ok(new { booking = BookingDto(r.Booking) });
    }

    [HttpPost("bookings/{id}/cancel")]
    public async Task<IActionResult> Cancel(string id, CancellationToken ct)
    {
        var r = await _meetings.CancelAsync(id, HttpContext.GetAdmin()!.MemberId, ct);
        if (r is null) return NotFound(Error("Booking not found.", "not_found"));
        if (r.Refusal is { } refusal)
            return Conflict(Error(refusal switch
            {
                "not_confirmed" => "This request is not confirmed yet: approve or decline it.",
                "past" => "This meeting's time has passed: it can no longer be cancelled.",
                _ => r.Booking.IsDeclined() ? "This request was declined." : "This booking is already cancelled.",
            }, refusal));
        _logger.LogInformation("meetings.cancel booking={Booking} by={Admin}", r.Booking.Id, HttpContext.GetAdmin()?.MemberId);
        return Ok(new
        {
            booking = BookingDto(r.Booking),
            emailed = r.Emailed,
        });
    }

    /// <summary>
    /// Emails a member or somebody on the waitlist their personal booking link, as the booking page
    /// does when they ask for it there. That page says nothing about who is known; this answers.
    /// </summary>
    [HttpPost("booking-links")]
    [AnswersRefusals]
    public async Task<object> SendBookingLink([FromBody] SendBookingLinkRequest body, CancellationToken ct) =>
        await _meetings.SendBookingLinkToAsync(Look.Choice("kind", body.Kind ?? "", "member", "applicant") ?? throw new Refusal("unknown_choice", "Say which kind: member or applicant."), body.Id ?? "", ct);

    /// <summary>
    /// "Send again": one attempt now to bring CadenceE up to date with this
    /// booking, even after the CRM refused it (once the cause is fixed).
    /// </summary>
    [HttpPost("bookings/{id}/resend")]
    public async Task<IActionResult> Resend(string id, CancellationToken ct)
    {
        var existing = await _store.GetBookingAsync(id, ct);
        if (existing is null) return NotFound(Error("Booking not found.", "not_found"));
        var booking = await _crm.SyncNowAsync(existing.Id, ct);
        if (booking is null) return NotFound(Error("Booking not found.", "not_found"));
        var dto = BookingDto(booking);
        _logger.LogInformation("meetings.crm.resend booking={Booking} pending={Pending} by={Admin}", booking.Id, dto.Crm.Pending, HttpContext.GetAdmin()?.MemberId);
        return Ok(new { booking = dto, synced = !dto.Crm.Pending });
    }
}
