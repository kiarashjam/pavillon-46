using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>What happened in a time, what matters most to this person first.</summary>
public static class LookNews
{
    // The last ones in the order of what matters: only a few of them, or they would hide the others.
    private const int TheRest = 5, MaxOfTheRest = 8;

    // Not in here: sign-ins, drafts and tests. Nobody missed anything by not seeing them.
    private static readonly List<string> Told = new()
    {
        "meeting_request", "meeting_cancelled", "meeting_declined", "meeting_confirmed", "waitlist_accepted", "waitlist_declined", "waitlist_under_review", "waitlist_reopened",
        "newsletter_sent", "newsletter_published", "new_member", "referral", "waitlist",
    };

    public static object Of(Club club, LookNewsRequest ask, string me)
    {
        var since = Since(club, ask.Since);
        var until = string.IsNullOrWhiteSpace(ask.Until) ? DateTimeOffset.MaxValue : Moment("until", ask.Until);
        if (until <= since) throw new Refusal("invalid_range", "until must be after since.");

        var news = club.Rows.SelectMany(club.Happened).Where(h => h.When >= since && h.When < until && Told.Contains(h.What)).ToList();
        // Each record once, with the last that happened to it: the rest is in its history. What they did themselves is no news.
        var rows = news.GroupBy(h => h.Row).Select(row => row.MaxBy(h => h.When)!).Where(h => h.WhoId != me).ToList();
        var items = rows.GroupBy(h => Rank(club, h, me)).OrderBy(rank => rank.Key)
            .SelectMany(rank => rank.OrderByDescending(h => h.When).ThenBy(h => club.CardOf(h.Row).Id, StringComparer.Ordinal).Take(rank.Key == TheRest ? MaxOfTheRest : int.MaxValue))
            .Take(Look.Take(ask.Take)).ToList();
        Dictionary<string, int> Counts(IEnumerable<Happening> some) => some.GroupBy(h => h.What).OrderBy(g => Told.IndexOf(g.Key)).ToDictionary(g => g.Key, g => g.Count());
        return new
        {
            since = Look.Moment(since),
            counts = Counts(news),
            mine = news.Any(h => h.WhoId == me) ? Counts(news.Where(h => h.WhoId == me)) : null,
            items = items.Select(h => Show(club, h)),
            moreItems = rows.Count > items.Count ? rows.Count - items.Count : (int?)null,
        };
    }

    /// <summary>The smaller, the more it matters to this person.</summary>
    private static int Rank(Club club, Happening h, string me) => h.Row switch
    {
        // A guest waits for an answer: first of the one who would meet them, or of anybody.
        MeetingBooking b when h.What == "meeting_request" => !b.IsRequested() || club.IsOver(b) ? TheRest : string.IsNullOrEmpty(b.HostId) || b.HostId == me ? 0 : 1,
        // What was decided about a meeting of theirs, and then about the others.
        MeetingBooking b when b.HostId == me => 2,
        _ => h.What is "new_member" or "referral" or "waitlist" ? 4 : 3,
    };

    private static object Show(Club club, Happening h)
    {
        var card = club.CardOf(h.Row);
        var wrote = h switch
        {
            { What: "meeting_request", Row: MeetingBooking b } => b.Message,
            { What: "referral" or "waitlist", Row: Applicant a } => Look.Theirs(a.Message),
            _ => null,
        };
        return new
        {
            when = Look.Moment(h.When),
            what = h.What,
            kind = card.Kind,
            id = card.Id,
            title = card.Title,
            detail = h.Row is MeetingBooking meeting && club.HostName(meeting) is { } host ? $"{h.Text}, with {host}" : h.Text,
            text = Look.Text(wrote) is { } text ? Look.Start(text, 300) : null,
            who = h.Who,
            // The name and the words of somebody whom nobody here knows.
            fromOutside = h.Row is MeetingBooking or Applicant ? true : (bool?)null,
        };
    }

    /// <summary>A moment, or a day from its start in Lutry.</summary>
    private static DateTimeOffset Since(Club club, string? said)
    {
        var since = Moment("since", said);
        return club.Today.DayNumber - MeetingCalendar.TodayInZurich(since.UtcDateTime).DayNumber is < 0 or > 31
            ? throw new Refusal("invalid_range", "since must be in the past, at most 31 days ago.") : since;
    }

    private static DateTimeOffset Moment(string what, string? said)
    {
        // The first and the last days of the calendar have no moment.
        if (MeetingCalendar.TryParseDate(said, out var day) && day.Year is > 1 and < 9999) return MeetingCalendar.ResolveInstant(day, TimeOnly.MinValue);
        return Look.At(said) is { Year: > 1 and < 9999 } moment ? moment : throw new Refusal("invalid_range", $"{what} must be a day as yyyy-MM-dd, or a moment as 2026-12-24T09:30:00Z.");
    }
}
