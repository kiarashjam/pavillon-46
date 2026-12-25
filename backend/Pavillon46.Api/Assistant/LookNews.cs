using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>What happened since a moment, what presses most first.</summary>
public static class LookNews
{
    // Not in here: sign-ins, drafts and tests. Nobody missed anything by not seeing them.
    private static readonly List<string> Pressing = new()
    {
        "meeting_request", "meeting_cancelled", "meeting_declined", "meeting_confirmed", "new_member",
        "waitlist_accepted", "waitlist_declined", "waitlist_under_review", "waitlist_reopened", "newsletter_sent", "newsletter_published", "referral", "waitlist",
    };

    public static object Of(Club club, LookNewsRequest ask, string me)
    {
        var since = Since(club, ask.Since);
        var news = club.Rows.SelectMany(club.Happened).Where(h => h.When >= since && Pressing.Contains(h.What)).ToList();
        // Each record once, with the last that happened to it: the rest is in its history. What they did themselves is no news.
        var items = news.GroupBy(h => h.Row).Select(row => row.MaxBy(h => h.When)!)
            .Where(h => h.WhoId != me)
            .OrderBy(h => Pressing.IndexOf(h.What)).ThenByDescending(h => h.When).ThenBy(h => club.CardOf(h.Row).Id, StringComparer.Ordinal).ToList();
        var take = Look.Take(ask.Take);
        return new
        {
            since = Look.Moment(since),
            counts = news.GroupBy(h => h.What).OrderBy(g => Pressing.IndexOf(g.Key)).ToDictionary(g => g.Key, g => g.Count()),
            items = items.Take(take).Select(h => Show(club.CardOf(h.Row), h)),
            moreItems = items.Count > take ? items.Count - take : (int?)null,
        };
    }

    private static object Show(Card card, Happening h) =>
        new { when = Look.Moment(h.When), what = h.What, kind = card.Kind, id = card.Id, title = card.Title, detail = h.Text, who = h.Who };

    /// <summary>A moment, or a day from its start in Lutry.</summary>
    private static DateTimeOffset Since(Club club, string? said)
    {
        DateTimeOffset? moment = null;
        if (!MeetingCalendar.TryParseDate(said, out var day))
        {
            moment = Look.At(said) ?? throw new Refusal("invalid_range", "Say since when: a day as yyyy-MM-dd, or a moment as 2026-12-24T09:30:00Z.");
            day = MeetingCalendar.TodayInZurich(moment.Value.UtcDateTime);
        }
        // Before the day is made a moment: the first days of the calendar have none.
        if (club.Today.DayNumber - day.DayNumber is < 0 or > 31) throw new Refusal("invalid_range", "since must be in the past, at most 31 days ago.");
        return moment ?? MeetingCalendar.ResolveInstant(day, TimeOnly.MinValue);
    }
}
