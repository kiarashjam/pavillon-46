using System.Globalization;
using Pavillon46.Api.Models;

namespace Pavillon46.Api.Services;

/// <summary>
/// The slot maths for meeting booking, kept pure (no I/O, "now" passed in) so
/// the rules read in one place. Every date and time is wall-clock
/// Europe/Zurich: the club is there, and so is everyone who meets it.
/// </summary>
public static class MeetingCalendar
{
    public const string TimeZoneId = "Europe/Zurich";

    public const int MinSlotMinutes = 10;
    public const int MaxSlotMinutes = 240;
    public const int MaxNoticeHours = 24 * 30;
    public const int MinHorizonDays = 1;
    public const int MaxHorizonDays = 365;

    // Windows hosts without ICU know Zurich only by its Windows id.
    public static TimeZoneInfo Zurich { get; } =
        TimeZoneInfo.TryFindSystemTimeZoneById(TimeZoneId, out var tz) ? tz
        : TimeZoneInfo.TryFindSystemTimeZoneById("W. Europe Standard Time", out var win) ? win
        : TimeZoneInfo.Utc;

    public static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact((value ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact((value ?? "").Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    public static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string FormatTime(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static DateOnly TodayInZurich(DateTime utcNow) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), Zurich));

    /// <summary>
    /// The instant a Zurich wall-clock time names, with its offset (+01:00 in
    /// winter, +02:00 in summer). Null for a time the spring-forward skips
    /// (02:00–02:59 on the last Sunday of March), which is never offered as a
    /// slot. A time the autumn fall-back repeats (02:00–02:59 on the last Sunday
    /// of October) is always read as its first occurrence, summer time (+02:00),
    /// so the same slot always names the same instant.
    /// </summary>
    public static DateTimeOffset? ToInstant(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        if (Zurich.IsInvalidTime(local)) return null;
        var offset = Zurich.IsAmbiguousTime(local)
            ? Zurich.GetAmbiguousTimeOffsets(local).Max()
            : Zurich.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }

    /// <summary>
    /// Like <see cref="ToInstant"/>, but never empty-handed: a skipped time moves
    /// forward past the gap, as a wall clock does (02:30 → 03:30 +02:00).
    /// </summary>
    public static DateTimeOffset ResolveInstant(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        for (var i = 0; i < 24 * 60 && Zurich.IsInvalidTime(local); i++) local = local.AddMinutes(1);
        if (Zurich.IsInvalidTime(local)) local = date.ToDateTime(time, DateTimeKind.Unspecified);
        var offset = Zurich.IsAmbiguousTime(local)
            ? Zurich.GetAmbiguousTimeOffsets(local).Max()
            : Zurich.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }

    /// <summary>
    /// "2026-11-20T10:00:00+01:00": always a full ISO 8601 date and time with its
    /// offset (the CRM refuses anything less). "" only for a stored date or time
    /// that does not parse, which validation never lets in.
    /// </summary>
    public static string StartsAt(string date, string time) =>
        TryParseDate(date, out var d) && TryParseTime(time, out var t)
            ? ResolveInstant(d, t).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)
            : "";

    /// <summary>ISO weekday, 1 = Monday … 7 = Sunday.</summary>
    public static int IsoDay(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;

    public static bool IsStatus(string? value) => value is "open" or "full" or "closed";

    /// <summary>
    /// Brings a stored or submitted settings record within bounds: seven
    /// weekdays, Monday first; a slot length, notice and horizon in range;
    /// clean, unique notification addresses; at least one way to meet.
    /// </summary>
    public static MeetingSettings Normalize(MeetingSettings s)
    {
        var defaults = MeetingWeekday.Defaults();
        var byDay = (s.Weekdays ?? new()).Where(w => w is not null && w.Day is >= 1 and <= 7)
            .GroupBy(w => w.Day).ToDictionary(g => g.Key, g => g.Last());
        s.Weekdays = defaults.Select(d => byDay.TryGetValue(d.Day, out var w)
            ? new MeetingWeekday
            {
                Day = d.Day,
                Open = w.Open,
                From = TryParseTime(w.From, out var f) ? FormatTime(f) : d.From,
                To = TryParseTime(w.To, out var t) ? FormatTime(t) : d.To,
            }
            : d).ToList();
        s.SlotMinutes = Math.Clamp(s.SlotMinutes <= 0 ? 45 : s.SlotMinutes, MinSlotMinutes, MaxSlotMinutes);
        s.MinNoticeHours = Math.Clamp(s.MinNoticeHours, 0, MaxNoticeHours);
        s.HorizonDays = Math.Clamp(s.HorizonDays, MinHorizonDays, MaxHorizonDays);
        s.NotifyEmails = (s.NotifyEmails ?? new())
            .Select(e => (e ?? "").Trim())
            .Where(e => e.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        // Known ways to meet only, each once, in the page's order; none left
        // would leave nothing to book, so that means the default ones. A record
        // from before the current set of ways moves to that default, once: what
        // is saved from here on carries the revision and keeps its choice.
        var kinds = (s.MeetingTypes ?? new()).Where(MeetingKinds.IsKind).ToHashSet();
        if (s.MeetingTypesRevision < MeetingKinds.Revision) kinds.Clear();
        s.MeetingTypesRevision = MeetingKinds.Revision;
        s.MeetingTypes = kinds.Count == 0 ? MeetingKinds.Default.ToList() : MeetingKinds.All.Where(kinds.Contains).ToList();
        // One buffer per way to meet, in the page's order: the stored one,
        // within bounds, else the default for that way.
        var stored = (s.Buffers ?? new()).Where(b => b is not null && MeetingKinds.IsKind(b.Type))
            .GroupBy(b => b.Type).ToDictionary(g => g.Key, g => g.Last());
        s.Buffers = MeetingKinds.All.Select(k =>
        {
            var (before, after) = stored.TryGetValue(k, out var b) ? (b.Before, b.After) : MeetingBuffer.DefaultFor(k);
            return new MeetingBuffer
            {
                Type = k,
                Before = Math.Clamp(before, 0, MeetingBuffer.MaxMinutes),
                After = Math.Clamp(after, 0, MeetingBuffer.MaxMinutes),
            };
        }).ToList();
        return s;
    }

    /// <summary>
    /// Brings a stored or submitted host within bounds, as <see cref="Normalize(MeetingSettings)"/>
    /// does the settings: seven weekdays, known ways to meet, and its set-apart
    /// dates valid, each once, soonest first, the past ones dropped.
    /// </summary>
    public static MeetingHost Normalize(MeetingHost h, DateOnly today)
    {
        var defaults = MeetingWeekday.Defaults();
        var byDay = (h.Weekdays ?? new()).Where(w => w is not null && w.Day is >= 1 and <= 7)
            .GroupBy(w => w.Day).ToDictionary(g => g.Key, g => g.Last());
        h.Weekdays = defaults.Select(d => byDay.TryGetValue(d.Day, out var w)
            ? new MeetingWeekday
            {
                Day = d.Day,
                Open = w.Open,
                From = TryParseTime(w.From, out var f) ? FormatTime(f) : d.From,
                To = TryParseTime(w.To, out var t) ? FormatTime(t) : d.To,
            }
            : d).ToList();
        var kinds = (h.MeetingTypes ?? new()).Where(MeetingKinds.IsKind).ToHashSet();
        h.MeetingTypes = MeetingKinds.All.Where(kinds.Contains).ToList();
        h.Days = (h.Days ?? new())
            .Where(d => d is not null && TryParseDate(d.Date, out var date) && date >= today)
            .Where(d => !d.Available || (TryParseTime(d.From, out var f) && TryParseTime(d.To, out var t) && t > f))
            .GroupBy(d => d.Date.Trim()).Select(g => g.Last())
            .Select(d => new MeetingHostDay
            {
                Date = d.Date.Trim(),
                Available = d.Available,
                From = d.Available && TryParseTime(d.From, out var f) ? FormatTime(f) : "",
                To = d.Available && TryParseTime(d.To, out var t) ? FormatTime(t) : "",
            })
            .OrderBy(d => d.Date, StringComparer.Ordinal)
            .Take(MeetingHost.MaxDays)
            .ToList();
        h.Name = (h.Name ?? "").Trim();
        return h;
    }

    /// <summary>What one date looks like, to the public and to the team.</summary>
    public sealed record DayPlan(
        DateOnly Date,
        // What the public sees: "open" (bookable now), "full" or "closed".
        string Status,
        // What the team set for the date (override, else weekday): "open" | "full" | "closed".
        string Configured,
        // "override" when the team set this date apart, else "weekday".
        string Source,
        bool WeekdayOpen,
        string From,
        string To,
        // Free slots, "HH:mm", in order. Empty unless Status is "open".
        IReadOnlyList<string> FreeSlots,
        // Every slot the hours hold, booked or not.
        int SlotCount,
        // Bookings holding a slot on this date: confirmed, or requested and waiting.
        int Bookings,
        // For each free slot, who could take it, by way to meet: slot → way →
        // host ids, the one to give it to first. A slot is free when at least
        // one way has a taker. With no hosts the one taker is "" (nobody named).
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> Takers,
        // How many of the team have hours that hold at least one of this
        // date's slots, meeting a way on offer (1 with no hosts): 0 on an open
        // day is why it shows nothing.
        int People,
        // Each person who takes meetings, on this date, by name. Empty with no
        // hosts. For the admin calendar only: never part of a public answer.
        IReadOnlyList<Presence> Team)
    {
        /// <summary>The ways to meet a free slot can be asked for, in the page's order.</summary>
        public IReadOnlyList<string> KindsAt(string slot) =>
            Takers.TryGetValue(slot, out var byKind) ? MeetingKinds.All.Where(byKind.ContainsKey).ToList() : Array.Empty<string>();
    }

    /// <summary>
    /// One of the team on one date, as the admin calendar shows them: there or
    /// away, on which hours, and whether the date was set apart or follows
    /// their usual week. The guest is never told who meets them, so this stays
    /// out of every public answer.
    /// </summary>
    public sealed record Presence(
        string Id,
        string Name,
        // The date as it stands: there on these hours ("HH:mm"), or away (both "").
        bool There,
        string From,
        string To,
        // Set apart for this date; false while it follows the usual week.
        bool Apart,
        // What their usual week says for this weekday. The hours are given even
        // for a weekday they are away, when it has some: what to start from
        // when someone is put in for one such date.
        bool UsualThere,
        string UsualFrom,
        string UsualTo,
        // The ways on offer that they meet, in the page's order.
        IReadOnlyList<string> Kinds,
        // Their hours hold at least one of the date's slots, one of the ways on
        // offer. False for someone there: nobody can book them that date.
        bool Covers);

    /// <summary>One person's hours on one date, in minutes of the day.</summary>
    private sealed record Person(string Id, string Name, int From, int To, IReadOnlySet<string> Kinds, bool TakesAll);

    /// <summary>A booking holding time on the date being planned.</summary>
    private sealed record Held(int Start, int End, string Kind, string HostId);

    private static int Minutes(TimeOnly t) => t.Hour * 60 + t.Minute;

    /// <summary>
    /// Who takes meetings on a date. With no host: one diary on the team's
    /// hours, meeting every way on offer, holding every booking (as before
    /// hosts). With hosts: each one who is there that date, on the hours of the
    /// date they set apart, else of their weekday. <c>Team</c> lists every one
    /// of them, away or not, for the admin calendar (its <c>Covers</c> is
    /// filled in by <see cref="PlanDay"/>, which knows the date's slots).
    /// </summary>
    private static (List<Person> People, List<Presence> Team) PeopleOn(DateOnly date, MeetingSettings settings, MeetingWeekday weekday, IReadOnlyList<MeetingHost>? hosts)
    {
        var offered = settings.MeetingTypes.ToHashSet();
        var active = (hosts ?? Array.Empty<MeetingHost>()).Where(h => h is not null && h.Active && !string.IsNullOrEmpty(h.Id)).ToList();
        if (active.Count == 0)
        {
            var diary = TryParseTime(weekday.From, out var f) && TryParseTime(weekday.To, out var t) && t > f
                ? new List<Person> { new("", "", Minutes(f), Minutes(t), offered, TakesAll: true) }
                : new List<Person>();
            return (diary, new List<Presence>());
        }

        var key = FormatDate(date);
        var people = new List<Person>();
        var team = new List<Presence>();
        foreach (var h in active)
        {
            // Their usual week, for this weekday.
            TimeOnly usualFrom = default, usualTo = default;
            var rule = (h.Weekdays ?? new()).FirstOrDefault(w => w is not null && w.Day == IsoDay(date));
            var usualHours = rule is not null && TryParseTime(rule.From, out usualFrom) && TryParseTime(rule.To, out usualTo) && usualTo > usualFrom;
            var usualThere = usualHours && rule!.Open;

            // The date they set apart, else that weekday.
            var apart = (h.Days ?? new()).LastOrDefault(d => d is not null && d.Date == key);
            var (there, from, to) = (usualThere, usualFrom, usualTo);
            if (apart is not null)
                there = apart.Available && TryParseTime(apart.From, out from) && TryParseTime(apart.To, out to) && to > from;

            var kinds = (h.MeetingTypes ?? new()).Where(offered.Contains).ToHashSet();
            team.Add(new Presence(h.Id, h.Name ?? "",
                there, there ? FormatTime(from) : "", there ? FormatTime(to) : "",
                Apart: apart is not null,
                usualThere, usualHours ? FormatTime(usualFrom) : "", usualHours ? FormatTime(usualTo) : "",
                MeetingKinds.All.Where(kinds.Contains).ToList(),
                Covers: false));
            if (!there) continue;
            people.Add(new Person(h.Id, h.Name ?? "", Minutes(from), Minutes(to), kinds, TakesAll: false));
        }
        return (people, team);
    }

    /// <summary>
    /// Whether a meeting of this kind at [start, end) would sit too close to one
    /// this person already holds: overlapping it, or leaving less than the
    /// larger of the two buffers that meet (the earlier meeting's "after", the
    /// later one's "before"). A booking with nobody named holds everyone's time
    /// until the team says whose it is.
    /// </summary>
    private static bool Clashes(Person person, int start, int end, string kind, IEnumerable<Held> held, MeetingSettings settings)
    {
        var mine = settings.BufferFor(kind);
        foreach (var b in held)
        {
            if (!person.TakesAll && b.HostId.Length > 0 && b.HostId != person.Id) continue;
            var theirs = settings.BufferFor(b.Kind);
            if (end <= b.Start)
            {
                if (b.Start - end < Math.Max(mine.After, theirs.Before)) return true;
            }
            else if (b.End <= start)
            {
                if (start - b.End < Math.Max(theirs.After, mine.Before)) return true;
            }
            else return true;
        }
        return false;
    }

    private static List<Held> HeldOn(DateOnly date, IEnumerable<MeetingBooking> bookings, string? exceptId = null) =>
        bookings
            .Where(b => b.HoldsSlot() && b.Date == FormatDate(date) && b.Id != exceptId && TryParseTime(b.Time, out _))
            .Select(b =>
            {
                TryParseTime(b.Time, out var t);
                var start = Minutes(t);
                return new Held(start, start + Math.Max(1, b.DurationMinutes), MeetingKinds.Of(b.MeetingType), b.HostId ?? "");
            })
            .ToList();

    /// <summary>
    /// Whether giving a booking to this host would put it too close to another
    /// meeting of theirs that day (the console's "change who takes it"). Their
    /// hours and the ways they meet are not checked: the team may decide
    /// someone takes a meeting outside them.
    /// </summary>
    public static bool HostIsBusy(MeetingBooking booking, string hostId, MeetingSettings settings, IEnumerable<MeetingBooking> bookings)
    {
        if (!TryParseDate(booking.Date, out var date) || !TryParseTime(booking.Time, out var time)) return false;
        var start = Minutes(time);
        var held = HeldOn(date, bookings, exceptId: booking.Id).Where(b => b.HostId == hostId);
        var person = new Person(hostId, "", 0, 24 * 60, new HashSet<string>(), TakesAll: false);
        return Clashes(person, start, start + Math.Max(1, booking.DurationMinutes), MeetingKinds.Of(booking.MeetingType), held, settings);
    }

    /// <summary>
    /// Plans one date. Public status: closed when the date is past, beyond the
    /// horizon, closed by its weekday or an override, has no slot in its hours,
    /// or every slot starts within the minimum notice; full when the team marked
    /// it full or every bookable slot is taken; open otherwise, with the free
    /// slots. A slot is free while someone of the team can take it one way at
    /// least: there on those hours, meeting that way, and not too close to a
    /// meeting they hold (overlapping it, or inside a buffer). Bookings made
    /// before the slot length changed still block the time they hold. A request
    /// the team has not answered yet holds its time like a confirmed meeting.
    /// A day nobody has hours on is closed, not full.
    /// </summary>
    public static DayPlan PlanDay(
        DateOnly date,
        MeetingSettings settings,
        MeetingDayOverride? dayOverride,
        IEnumerable<MeetingBooking> bookings,
        DateTime utcNow,
        IReadOnlyList<MeetingHost>? hosts = null)
    {
        var weekday = settings.Weekdays.FirstOrDefault(w => w.Day == IsoDay(date))
            ?? MeetingWeekday.Defaults()[IsoDay(date) - 1];
        var hasOverride = dayOverride is not null && IsStatus(dayOverride.Status);
        var configured = hasOverride ? dayOverride!.Status : (weekday.Open ? "open" : "closed");
        var source = hasOverride ? "override" : "weekday";

        var booked = HeldOn(date, bookings);
        var (people, team) = PeopleOn(date, settings, weekday, hosts);

        // The day's slots. A start the spring-forward skips does not exist on
        // the clock, so it is not a slot at all (ToInstant is null for it).
        var grid = new List<TimeOnly>();
        var slot = settings.SlotMinutes;
        if (TryParseTime(weekday.From, out var from) && TryParseTime(weekday.To, out var to) && slot > 0)
        {
            var end = to.Hour * 60 + to.Minute;
            for (var m = from.Hour * 60 + from.Minute; m + slot <= end; m += slot)
            {
                var start = new TimeOnly(m / 60, m % 60);
                if (ToInstant(date, start) is not null) grid.Add(start);
            }
        }

        // Who of them could take at least one of the day's slots, notice aside.
        var covers = people.Where(p => p.Kinds.Count > 0 && grid.Any(t => Minutes(t) >= p.From && Minutes(t) + slot <= p.To)).ToList();
        var covering = covers.Count;
        var coveringIds = covers.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var presence = team
            .Select(p => p with { Covers = coveringIds.Contains(p.Id) })
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .ToList();
        var none = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();
        DayPlan Plan(string status, IReadOnlyList<string> free, IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>? takers = null) => new(
            date, status, configured, source, weekday.Open, weekday.From, weekday.To, free, grid.Count, booked.Count,
            takers ?? none, covering, presence);

        var today = TodayInZurich(utcNow);
        if (date < today || date > today.AddDays(settings.HorizonDays) || configured == "closed" || grid.Count == 0)
            return Plan("closed", Array.Empty<string>());
        if (configured == "full")
            return Plan("full", Array.Empty<string>());

        var earliest = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)).AddHours(settings.MinNoticeHours);
        var bookable = grid.Where(t => ToInstant(date, t)!.Value >= earliest).ToList();
        if (bookable.Count == 0)
            return Plan("closed", Array.Empty<string>());

        // Who could take each slot, each way. Given first to the person who
        // meets the fewest ways (a video call stays possible for as long as
        // the one who takes them is free), then to whoever has the lighter day.
        var load = booked.Where(b => b.HostId.Length > 0).GroupBy(b => b.HostId).ToDictionary(g => g.Key, g => g.Count());
        var takers = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();
        var staffed = false;
        foreach (var t in bookable)
        {
            var start = Minutes(t);
            var there = people.Where(p => p.Kinds.Count > 0 && start >= p.From && start + slot <= p.To).ToList();
            if (there.Count == 0) continue;
            staffed = true;
            var byKind = new Dictionary<string, IReadOnlyList<string>>();
            foreach (var kind in settings.MeetingTypes)
            {
                var who = there
                    .Where(p => p.Kinds.Contains(kind) && !Clashes(p, start, start + slot, kind, booked, settings))
                    .OrderBy(p => p.Kinds.Count)
                    .ThenBy(p => load.GetValueOrDefault(p.Id))
                    .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(p => p.Id, StringComparer.Ordinal)
                    .Select(p => p.Id)
                    .ToList();
                if (who.Count > 0) byKind[kind] = who;
            }
            if (byKind.Count > 0) takers[FormatTime(t)] = byKind;
        }
        // Nobody has hours on any slot still bookable: there is nothing to be
        // full of, so the day is closed.
        if (!staffed)
            return Plan("closed", Array.Empty<string>());

        var free = bookable.Select(FormatTime).Where(takers.ContainsKey).ToList();
        return Plan(free.Count == 0 ? "full" : "open", free, takers);
    }
}
