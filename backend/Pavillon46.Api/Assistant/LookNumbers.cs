using Microsoft.Extensions.Options;
using Pavillon46.Api.Controllers;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>
/// Counts for a period, always beside the period before, and how things are now. The site keeps no history of what was
/// changed: a state counted here is the one of today, of what came in the period.
/// </summary>
public sealed class LookNumbers
{
    // A series in time may be longer than other groups: a year of weeks, a quarter of days.
    private const int MaxInTime = 100;
    private const int MaxGaps = 10;
    // So many days with the very same number of visitors, and at least so many of them, are no coincidence.
    private const int AlikeDays = 7, AlikeVisitors = 3;
    // Of the pages and the sources that come unasked.
    private const int MaxTop = 5;

    private readonly ClubReader _reader;
    private readonly IActivityStore _activity;
    private readonly ActivityOptions _options;
    private readonly SiteOptions _site;
    private readonly TimeProvider _clock;

    public LookNumbers(ClubReader reader, IActivityStore activity, IOptions<ActivityOptions> options, IOptions<SiteOptions> site, TimeProvider clock)
    {
        _reader = reader;
        _activity = activity;
        _options = options.Value;
        _site = site.Value;
        _clock = clock;
    }

    /// <summary>Whole days in Swiss time, both included.</summary>
    private readonly record struct Span(DateOnly From, DateOnly To, DateOnly Today)
    {
        public bool Has(DateOnly? day) => day >= From && day <= To;

        /// <summary>
        /// What to compare with. A period that begins on the first of a month: the same days of the months before, and a
        /// whole month with a whole one. A week, or its first days: the same weekdays of the week before, because the days
        /// directly before a Monday are a weekend. Any other: as many days directly before. Of one that is not over, only the
        /// days until today: beside a whole month, half of one would look like a loss.
        /// </summary>
        public Span Before()
        {
            var to = From <= Today && Today < To ? Today : To;
            // One that goes on after its first week is a week only while that is all there is of it, and never when it begins with a month.
            // A Monday alone is a day.
            var isWeek = From.DayOfWeek == DayOfWeek.Monday && (From.Day == 1 ? To : to) < From.AddDays(7) && (To > From || From == Today);
            if (isWeek) return this with { From = From.AddDays(-7), To = to.AddDays(-7) };
            if (From.Day != 1) return this with { From = From.AddDays(From.DayNumber - to.DayNumber - 1), To = From.AddDays(-1) };
            var months = (to.Year - From.Year) * 12 + to.Month - From.Month + 1;
            return this with { From = From.AddMonths(-months), To = to.Day == DateTime.DaysInMonth(to.Year, to.Month) ? From.AddDays(-1) : to.AddMonths(-months) };
        }
    }

    public async Task<object> OfAsync(LookNumbersRequest ask, CancellationToken ct)
    {
        var what = Look.Choice("number", ask.What, "waitlist", "referrals", "members", "meetings", "newsletters", "visitors")
            ?? throw new Refusal("unknown_choice", "Say what to count: waitlist, referrals, members, meetings, newsletters or visitors.");
        var by = Look.Choice($"way to group {what}", ask.By, new[] { "day", "week", "month" }.Concat(what switch
        {
            "waitlist" => new[] { "status", "language", "referrer" },
            "referrals" => new[] { "status", "referrer" },
            "members" => new[] { "status", "language" },
            "meetings" => new[] { "status", "way", "host" },
            "visitors" => new[] { "hour", "page", "source", "device" },
            _ => Array.Empty<string>(),
        }).ToArray());

        var today = MeetingCalendar.TodayInZurich(_clock.GetUtcNow().UtcDateTime);
        var days = Look.Days(ask.From, ask.To);
        var to = days.To ?? (days.From > today ? days.From.Value : today);
        var span = new Span(days.From ?? to.AddDays(-29), to, today);
        if (span.To.DayNumber - span.From.DayNumber > 3660 || span.From.Year < 2000) throw new Refusal("invalid_range", "At most ten years at once, from 2000 on.");

        if (what == "visitors") return await VisitorsAsync(span, by, ct);
        var club = await _reader.ReadAsync(ct);
        return what switch
        {
            "waitlist" => Waitlist(club, span, by),
            "referrals" => Referrals(club, span, by),
            "members" => Members(club, span, by),
            "meetings" => Meetings(club, span, by),
            _ => Newsletters(club, span, by),
        };
    }

    private static object Waitlist(Club club, Span span, string? by)
    {
        var waiting = club.Applicants.Select(club.WaitingDays).Where(days => days is not null).ToList();
        return Answer(span, by, club.Applicants, a => Look.DayOf(a.CreatedAt),
            (rows, _) => new
            {
                joined = rows.Count,
                differentPeople = rows.Select(club.PersonOf).Distinct().Count(),
                referred = rows.Count(a => club.ReferrerName(a) is not null),
                stillWaiting = rows.Count(a => club.WaitingDays(a) is not null),
                accepted = rows.Count(a => a.Status == "accepted"),
                declined = rows.Count(a => a.Status == "declined"),
            },
            now: new { entries = club.Applicants.Count, waiting = waiting.Count, longestWaitingDays = waiting.Max() },
            key: a => by switch { "status" => (a.Status, null), "language" => (a.PreferredLanguage, null), _ => club.ReferrerKey(a) });
    }

    private static object Referrals(Club club, Span span, string? by)
    {
        var referrals = club.Applicants.Where(a => club.ReferrerName(a) is not null).ToList();
        return Answer(span, by, referrals, a => Look.DayOf(a.AsReferred?.ReferredAt ?? a.CreatedAt),
            (rows, _) => new
            {
                referrals = rows.Count,
                membersWhoReferred = rows.Select(club.ReferrerKey).Distinct().Count(),
                stillWaiting = rows.Count(a => club.WaitingDays(a) is not null),
                accepted = rows.Count(a => a.Status == "accepted"),
                declined = rows.Count(a => a.Status == "declined"),
            },
            now: new { referrals = referrals.Count, freeMonths = club.Members.Sum(club.FreeMonths) },
            key: a => by == "status" ? (a.Status, null) : club.ReferrerKey(a));
    }

    private static object Members(Club club, Span span, string? by) =>
        Answer(span, by, club.Members, m => Look.DayOf(m.CreatedAt),
            (rows, days) => new
            {
                accountsOpened = rows.Count,
                openedFromTheCrm = rows.Count(m => m.Source.Length > 0),
                haveSignedIn = rows.Count(m => !string.IsNullOrEmpty(m.LastLoginAt)),
                accountsAtTheEnd = club.Members.Count(m => Look.DayOf(m.CreatedAt) <= days.To),
            },
            now: new
            {
                accounts = club.Members.Count,
                active = club.Members.Count(m => m.Status == "active"),
                inactive = club.Members.Count(m => m.Status == "inactive"),
                suspended = club.Members.Count(m => m.Status == "suspended"),
                neverSignedIn = club.Members.Count(m => string.IsNullOrEmpty(m.LastLoginAt)),
                newslettersOff = club.Members.Count(m => m.NewsletterOptOut),
                membershipStartUnknown = club.Members.Count(m => string.IsNullOrEmpty(m.MembershipStartDate)),
            },
            key: m => (by == "status" ? m.Status : m.PreferredLanguage, null));

    private static object Meetings(Club club, Span span, string? by) =>
        Answer(span, by, club.Meetings, b => Look.DayOf(b.CreatedAt),
            (rows, days) => new
            {
                asked = rows.Count,
                toAnswer = rows.Count(b => b.IsRequested() && !club.IsOver(b)),
                neverAnswered = rows.Count(club.NeverAnswered),
                confirmed = rows.Count(b => b.IsBooked()),
                declined = rows.Count(b => b.IsDeclined()),
                cancelled = rows.Count(b => Club.StateOf(b) == "cancelled"),
                hoursToAnswer = Average(rows.Select(b => (Look.At(b.DecidedAt) - Look.At(b.CreatedAt))?.TotalHours)),
                tookPlace = club.Meetings.Count(b => b.IsBooked() && club.IsOver(b) && MeetingCalendar.TryParseDate(b.Date, out var day) && days.Has(day)),
            },
            now: new
            {
                toAnswer = club.Meetings.Count(b => b.IsRequested() && !club.IsOver(b)),
                confirmedToCome = club.Meetings.Count(b => b.IsBooked() && !club.IsOver(b)),
                notInCrm = club.Meetings.Count(club.MissingInCrm),
            },
            key: b => by switch { "status" => (Club.StateOf(b), null), "way" => (Club.WayOf(b), null), _ => club.HostKey(b) });

    private static object Newsletters(Club club, Span span, string? by)
    {
        var sends = club.Newsletters.SelectMany(Club.SendsOf).ToList();
        return Answer(span, by, club.Newsletters, n => Look.DayOf(n.PublishedAt),
            (rows, days) =>
            {
                var sent = sends.Where(send => days.Has(Look.DayOf(send.SentAt))).ToList();
                return new { published = rows.Count, sends = sent.Count, emailsSent = sent.Sum(send => send.Sent), emailsFailed = sent.Sum(send => send.Failed) };
            },
            now: new
            {
                drafts = club.Newsletters.Count(n => n.Status == "draft"),
                published = club.Newsletters.Count(n => n.Status == "published"),
                sent = club.Newsletters.Count(n => n.Status == "sent"),
                membersWhoGetThem = club.Members.Count(m => NewsletterSender.IsEligibleRecipient(m, out _)),
            });
    }

    /// <summary>
    /// Counts only: neither the browsers themselves nor anything kept about one leaves the site. Who joined and who asked
    /// for a meeting are counted in the lists: a browser that was seen on the last page of a form is not a person who came.
    /// </summary>
    private async Task<object> VisitorsAsync(Span span, string? by, CancellationToken ct)
    {
        var report = await _activity.PageViewsAsync(span.Before().From, span.To, ct);
        // Not when there were more events than one report reads: then the counts are too low, and the oldest days look empty.
        var complete = !report.Meta.Truncated && report.Events.Count < _options.MaxReportLimit;
        var club = await _reader.ReadAsync(ct);
        // The first page of a visit says where it came from, and what the browser opens after it belongs to the same visit.
        var sources = new Dictionary<string, string>();
        string Source(ActivityEvent e)
        {
            if (_site.CameFrom(e) is { } site) sources[e.SessionId] = site;
            return sources.GetValueOrDefault(e.SessionId, Club.NotRecorded);
        }
        var views = report.Events.Where(e => Look.At(e.Ts) is not null).OrderBy(e => Look.At(e.Ts))
            .Select(e => new View(TimeZoneInfo.ConvertTime(Look.At(e.Ts)!.Value, MeetingCalendar.Zurich), ActivityController.PageOf(e), Source(e), e.SessionId, e.UserAgent)).ToList();

        static (string, string?) Page(View v) => (v.Page is null ? "another address" : ActivityController.Pages[v.Page], null);
        static (string, string?) From(View v) => (v.Source, null);
        List<Look.Group>? Top(string split, IEnumerable<View> rows, Func<View, (string, string?)> key) =>
            by == split ? null : Look.Groups(rows, key, inOrder: false, some => Browsers(some)).Shown.Take(MaxTop).ToList();

        return Answer(span, by, views, v => v.Day,
            (rows, days) =>
            {
                var gaps = complete ? Gaps(days, rows.Select(v => v.Day)) : new List<Span>();
                bool InGap(string? at) => gaps.Any(gap => gap.Has(Look.DayOf(at)));
                return new
                {
                    visitors = Browsers(rows),
                    pageViews = rows.Count,
                    daysWithoutVisits = InWords(gaps),
                    // Whoever filled in one of these forms on such a day was on the site, and was not counted.
                    onDaysWithoutVisits = gaps.Count == 0 ? null : new
                    {
                        joinedWaitlist = club.Applicants.Count(a => Club.JoinedThemselves(a) && InGap(a.CreatedAt)),
                        askedForMeeting = club.Meetings.Count(b => InGap(b.CreatedAt)),
                    },
                    sameEveryDay = complete ? SameEveryDay(days, rows) : null,
                    // The way to the waitlist and to a meeting: how many opened each of these pages, and how many people came of it.
                    openedHome = Browsers(rows, "/"),
                    openedWaitlist = Browsers(rows, "/waitlist"),
                    joinedWaitlist = club.Applicants.Count(a => days.Has(Look.DayOf(a.CreatedAt))),
                    openedMeetings = Browsers(rows, "/rendez-vous", "/en/meeting"),
                    askedForMeeting = club.Meetings.Count(b => days.Has(Look.DayOf(b.CreatedAt))),
                };
            },
            key: v => by switch
            {
                "hour" => ($"{v.At:HH}:00", null),
                "page" => Page(v),
                "source" => From(v),
                _ => (v.Agent.Contains("Mobi", StringComparison.OrdinalIgnoreCase) || v.Agent.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "phone" : "computer", null),
            },
            size: rows => Browsers(rows),
            complete: complete,
            // Which pages, and from where: what people ask for next. Not the one that the answer is split by anyway.
            top: rows => new { pages = Top("page", rows, Page), sources = Top("source", rows, From) });
    }

    /// <summary>A page that was opened, on the Swiss clock.</summary>
    private sealed record View(DateTimeOffset At, string? Page, string Source, string Browser, string Agent)
    {
        public DateOnly Day => DateOnly.FromDateTime(At.DateTime);
    }

    /// <summary>How many browsers opened one of these pages, or any.</summary>
    private static int Browsers(IEnumerable<View> views, params string[] pages) =>
        views.Where(v => v.Browser.Length > 0 && (pages.Length == 0 || pages.Contains(v.Page))).Select(v => v.Browser).Distinct().Count();

    /// <summary>The days that are over and had no visit: nobody came, or nothing was counted.</summary>
    private static List<Span> Gaps(Span span, IEnumerable<DateOnly> visited)
    {
        var (days, gaps) = (visited.ToHashSet(), new List<Span>());
        for (var day = span.From; day <= span.To && day < span.Today; day = day.AddDays(1))
        {
            if (days.Contains(day)) continue;
            if (gaps.Count > 0 && gaps[^1].To == day.AddDays(-1)) gaps[^1] = gaps[^1] with { To = day };
            else gaps.Add(span with { From = day, To = day });
        }
        return gaps;
    }

    /// <summary>
    /// The longest row of days on each of which exactly as many browsers came: a program does that, people do not.
    /// <c>noSource</c>: of none of them the site knows where they came from.
    /// </summary>
    private static object? SameEveryDay(Span span, IEnumerable<View> rows)
    {
        var byDay = rows.ToLookup(v => v.Day);
        var (longest, row, visitors) = (new List<DateOnly>(), new List<DateOnly>(), 0);
        for (var day = span.From; day <= span.To && day < span.Today; day = day.AddDays(1))
        {
            var came = Browsers(byDay[day]);
            if (came != visitors) (row, visitors) = (new(), came);
            row.Add(day);
            if (came >= AlikeVisitors && row.Count > longest.Count) longest = row;
        }
        if (longest.Count < AlikeDays) return null;
        return new
        {
            days = InWords(span with { From = longest[0], To = longest[^1] }), visitors = Browsers(byDay[longest[0]]),
            noSource = longest.SelectMany(day => byDay[day]).All(v => v.Source == Club.NotRecorded) ? true : (bool?)null,
        };
    }

    private static string InWords(Span days) => days.From == days.To ? MeetingCalendar.FormatDate(days.From) : $"{MeetingCalendar.FormatDate(days.From)} to {MeetingCalendar.FormatDate(days.To)}";

    /// <summary>"2026-12-07 to 2026-12-12". Of many gaps the longest ones, and how many days are in the others. Null when there is none.</summary>
    private static List<string>? InWords(IReadOnlyCollection<Span> gaps)
    {
        static int Days(Span gap) => gap.To.DayNumber - gap.From.DayNumber + 1;
        var longest = gaps.OrderByDescending(Days).Take(MaxGaps).ToHashSet();
        return gaps.Count == 0 ? null : gaps.Where(longest.Contains)
            .Select(gap => InWords(gap))
            .Concat(gaps.Count > longest.Count ? new[] { $"and {gaps.Where(gap => !longest.Contains(gap)).Sum(Days)} more" } : []).ToList();
    }

    private static object Answer<T>(Span span, string? by, IEnumerable<T> rows, Func<T, DateOnly?> dayOf, Func<IReadOnlyList<T>, Span, object> count,
        object? now = null, Func<T, (string, string?)>? key = null, Func<IEnumerable<T>, int>? size = null, bool? complete = null, Func<IReadOnlyList<T>, object>? top = null)
    {
        var before = span.Before();
        var (inside, earlier) = (rows.Where(row => span.Has(dayOf(row))).ToList(), rows.Where(row => before.Has(dayOf(row))).ToList());
        var (groups, moreGroups) = by switch
        {
            null => default,
            "day" or "week" or "month" => InTime(span, by, inside, row => dayOf(row)!.Value, size),
            _ => Look.Groups(inside, key!, inOrder: by == "hour", size),
        };
        return new
        {
            from = span.From,
            to = span.To,
            // Today is not over: these counts can still grow.
            soFar = span.To >= span.Today ? true : (bool?)null,
            counts = count(inside, span),
            before = new { from = before.From, to = before.To, counts = count(earlier, before) },
            now,
            top = top?.Invoke(inside),
            groups,
            moreGroups,
            complete,
        };
    }

    /// <summary>One group for each day, week (named by its Monday) or month up to today, also where there was nothing.</summary>
    private static (List<Look.Group> Shown, int? More) InTime<T>(Span span, string by, IEnumerable<T> rows, Func<T, DateOnly> dayOf, Func<IEnumerable<T>, int>? size)
    {
        string Key(DateOnly day) => by switch
        {
            "day" => MeetingCalendar.FormatDate(day),
            "week" => MeetingCalendar.FormatDate(day.AddDays(1 - MeetingCalendar.IsoDay(day))),
            _ => MeetingCalendar.FormatDate(day)[..7],
        };
        var found = rows.ToLookup(row => Key(dayOf(row)));
        var last = span.To < span.Today ? span.To : span.Today;
        var keys = Enumerable.Range(0, Math.Max(0, last.DayNumber - span.From.DayNumber + 1)).Select(i => Key(span.From.AddDays(i))).Distinct().ToList();
        return (keys.TakeLast(MaxInTime).Select(k => Look.Group.Of((k, null), found[k], size)).ToList(), keys.Count > MaxInTime ? keys.Count - MaxInTime : null);
    }

    private static double? Average(IEnumerable<double?> hours) => hours.Average() is { } average ? Math.Round(average, 1) : null;
}
