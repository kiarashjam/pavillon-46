using Pavillon46.Api.Models;
using Pavillon46.Api.Services;
using DayPlan = Pavillon46.Api.Services.MeetingCalendar.DayPlan;

namespace Pavillon46.Api.Assistant;

/// <summary>What a change of dates does, day by day and in words: to show before somebody says yes, and after it.</summary>
public static class CalendarChange
{
    private sealed record Who(string Id, string Name, string Mode, string? From, string? To);

    /// <param name="people">Those the change is about, as they are after it.</param>
    public static object Of(IReadOnlyList<DayPlan> before, IReadOnlyList<DayPlan> after, IReadOnlyList<MeetingHost> people, IEnumerable<MeetingBooking> bookings, MeetingSettings settings, DateOnly today)
    {
        var meetings = bookings.Where(b => b.HoldsSlot()).OrderBy(b => b.Time, StringComparer.Ordinal).ToLookup(b => b.Date);
        var days = before.Zip(after).Select(day => new
        {
            date = MeetingCalendar.FormatDate(day.First.Date),
            changes = SetTo(day.First) != SetTo(day.Second) || !WhoOf(day.First, people).SequenceEqual(WhoOf(day.Second, people)),
            before = State(day.First, people),
            after = State(day.Second, people),
            meetings = meetings[MeetingCalendar.FormatDate(day.First.Date)].Select(b => new
            {
                id = b.Id,
                name = $"{b.FirstName} {b.LastName}".Trim(),
                time = b.Time,
                status = Club.StateOf(b),
                host = Look.Text(b.HostName),
            }),
        }).ToList();
        return new
        {
            changed = days.Count(day => day.changes),
            days,
            hints = after.SelectMany(day => Hints(day, people, meetings[MeetingCalendar.FormatDate(day.Date)].ToList(), settings, today).Select(text => (Text: text, day.Date)))
                .GroupBy(hint => hint.Text).Select(hint => new { text = hint.Key, dates = hint.Select(h => h.Date) }),
        };
    }

    private static object State(DayPlan day, IReadOnlyList<MeetingHost> people) => new
    {
        // What guests see, and from how many times they can choose.
        status = day.Status,
        free = day.FreeSlots.Count,
        // What to send to have the day like this again: the status, and each person.
        set = SetTo(day),
        hosts = WhoOf(day, people),
    };

    private static string SetTo(DayPlan day) => day.Source == "override" ? day.Configured : "default";

    // Whoever is not switched on for meetings is not part of the day.
    private static IEnumerable<Who> WhoOf(DayPlan day, IReadOnlyList<MeetingHost> people) => day.Team
        .Where(p => people.Any(named => named.Id == p.Id))
        .Select(p => new Who(p.Id, p.Name, !p.Apart ? "usual" : p.There ? "there" : "away", Look.Text(p.From), Look.Text(p.To)));

    /// <summary>What somebody could overlook, as the console says it beside the day (AdminMeetingCalendar.tsx).</summary>
    private static IEnumerable<string> Hints(DayPlan day, IReadOnlyList<MeetingHost> people, List<MeetingBooking> meetings, MeetingSettings settings, DateOnly today)
    {
        var named = day.Team.Where(p => people.Any(changed => changed.Id == p.Id)).ToList();
        var last = today.AddDays(settings.HorizonDays);

        foreach (var off in people.Where(p => day.Team.All(there => there.Id != p.Id)))
            yield return $"{off.Name} is not switched on for meetings, so this has no effect yet.";
        foreach (var away in named.Where(p => !p.There && meetings.Any(b => b.HostId == p.Id)))
            yield return $"{away.Name} still has meetings. Being away does not move them: give them to somebody else, or cancel them.";

        if (day.Configured != "open")
        {
            if (meetings.Count > 0) yield return "What is already booked or asked for stays.";
            if (named.Any(p => p.There && p.Apart)) yield return $"The day is {day.Configured}, so nobody can ask for a time, whoever is in.";
            yield break;
        }

        if (day.SlotCount == 0) yield return "The rules give this weekday no hours, so no time can be offered.";
        else if (day.Team.Count > 0 && day.Team.All(p => !p.There)) yield return "Nobody is in, so the booking page offers no time.";
        else if (day.Date > last) yield return $"Guests can book up to {MeetingCalendar.FormatDate(last)} for now. This counts once the day is within reach.";
        else if (day.Status == "closed" && day.People > 0) yield return $"Too soon for guests, who need {settings.MinNoticeHours} hours' notice.";

        foreach (var person in named.Where(p => p.There && !p.Covers && day.SlotCount > 0))
        {
            // Times as "HH:mm" sort as they read.
            var outside = string.CompareOrdinal(person.To, day.From) <= 0 || string.CompareOrdinal(person.From, day.To) >= 0;
            yield return outside
                ? $"{person.Name}'s hours are outside the times on offer ({day.From} to {day.To}), so nobody can book them."
                : $"{person.Name} is in, but no time of the day fits their hours and the ways they meet, so nobody can book them.";
        }
    }
}
