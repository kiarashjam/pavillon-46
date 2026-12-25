using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>Meetings and requests for one, in the order of the console: the next one first, then the past, newest first.</summary>
public static class LookMeetings
{
    public static object Of(Club club, LookMeetingsRequest ask, string me)
    {
        var status = Look.Choice("status", ask.Status, Club.MeetingStates);
        var way = Look.Choice("way to meet", ask.Way, Club.MeetingWays);
        var only = Look.Choice("filter", ask.Only, "never_answered", "not_in_crm");
        var groupBy = Look.Choice("way to group", ask.GroupBy, "month", "status", "way", "host");
        var host = Host(club, ask.Host, me);
        var (days, words, page) = (Look.Days(ask.From, ask.To), Look.Words(ask.Words), Look.Page.Of(ask, groupBy is not null));

        var meetings = club.Meetings
            .Where(b => status is null || Club.StateOf(b) == status)
            .Where(b => way is null || Club.WayOf(b) == way)
            .Where(b => host is null || (b.HostId ?? "") == host)
            .Where(b => only switch { "never_answered" => club.NeverAnswered(b), "not_in_crm" => club.MissingInCrm(b), _ => true })
            .Where(b => days.Has(MeetingCalendar.TryParseDate(b.Date, out var day) ? day : null))
            .Where(b => words(new[] { b.FirstName, b.LastName, b.Email, b.Place, b.Message }, b.Phone))
            .ToLookup(club.IsOver);
        static string When(MeetingBooking b) => $"{b.Date} {b.Time}";
        var sorted = meetings[false].OrderBy(When, StringComparer.Ordinal).ThenBy(b => b.Id, StringComparer.Ordinal)
            .Concat(meetings[true].OrderByDescending(When, StringComparer.Ordinal).ThenBy(b => b.Id, StringComparer.Ordinal)).ToList();

        var (groups, moreGroups) = groupBy is null ? default : Look.Groups(sorted.Select(b => groupBy switch
        {
            "month" => (b.Date.Length >= 7 ? b.Date[..7] : "unknown", null),
            "status" => (Club.StateOf(b), null),
            "way" => (Club.WayOf(b), null),
            _ => string.IsNullOrEmpty(b.HostId) ? ("nobody", null) : (club.HostName(b) ?? "", (string?)b.HostId),
        }), inOrder: groupBy == "month");

        return new { total = sorted.Count, page = page.Number, items = page.Items(sorted, b => Show(club, b)), groups, moreGroups };
    }

    /// <summary>The id that was meant, "" for nobody, or null for any host.</summary>
    private static string? Host(Club club, string? said, string me)
    {
        var id = said?.Trim();
        return id switch
        {
            null or "" => null,
            "me" => me,
            "nobody" => "",
            _ when club.AdminName(id) is not null || club.Meetings.Any(b => b.HostId == id) => id,
            _ => throw new LookRefusal("unknown_choice", $"There is no colleague with the id \"{Look.Start(id, 60)}\". Give an id, \"me\" or \"nobody\"."),
        };
    }

    private static object Show(Club club, MeetingBooking b) => new
    {
        kind = "meeting",
        id = b.Id,
        name = club.CardOf(b).Title,
        email = Look.Text(b.Email),
        phone = Look.Text(b.Phone),
        date = b.Date,
        time = b.Time,
        minutes = b.DurationMinutes,
        status = Club.StateOf(b),
        neverAnswered = club.NeverAnswered(b) ? true : (bool?)null,
        way = Club.WayOf(b),
        host = club.HostName(b),
        toDo = club.ToDo(b),
        language = b.Language,
        isMember = club.PersonOf(b).Accounts.Count > 0,
        onWaitlist = club.PersonOf(b).Entries.Count > 0,
        asked = Look.Moment(b.CreatedAt),
        crm = club.CrmWords(b),
        strangers = new { place = Look.Text(b.Place), message = Look.Text(b.Message) is { } message ? Look.Start(message, 200) : null },
    };
}
