using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>Meetings and requests for one, in the order of the console: the next one first, then the past, newest first.</summary>
public static class LookMeetings
{
    /// <summary>Requested or confirmed: what the team has in its calendar, or had.</summary>
    private const string Planned = "planned";

    public static object Of(Club club, LookMeetingsRequest ask, string me, WhoCouldTake couldTake)
    {
        var status = Look.Choice("status", ask.Status, Club.MeetingStates.Append(Planned).ToArray());
        var way = Look.Choice("way to meet", ask.Way, Club.MeetingWays);
        var only = Look.Choice("filter", ask.Only, "never_answered", "not_in_crm");
        var groupBy = Look.Choice("way to group", ask.GroupBy, "month", "status", "way", "host");
        var host = Host(club, ask.Host, me);
        var (days, page, fitting) = (Look.Days(ask.From, ask.To), Look.Page.Of(ask, groupBy is not null), LookSearch.Fitting(club, "meeting", ask.Words));

        var whatever = club.Meetings
            .Where(b => way is null || Club.WayOf(b) == way)
            .Where(b => host is null || (b.HostId ?? "") == host)
            .Where(b => only switch { "never_answered" => club.NeverAnswered(b), "not_in_crm" => club.MissingInCrm(b), _ => true })
            .Where(b => days.Has(MeetingCalendar.TryParseDate(b.Date, out var day) ? day : null))
            .Where(b => fitting?.Contains(b.Id) != false).ToList();
        var meetings = whatever.Where(b => status is null || (status == Planned ? b.HoldsSlot() : Club.StateOf(b) == status)).ToLookup(club.IsOver);
        static string When(MeetingBooking b) => $"{b.Date} {b.Time}";
        var sorted = meetings[false].OrderBy(When, StringComparer.Ordinal).ThenBy(b => b.Id, StringComparer.Ordinal)
            .Concat(meetings[true].OrderByDescending(When, StringComparer.Ordinal).ThenBy(b => b.Id, StringComparer.Ordinal)).ToList();

        var (groups, moreGroups) = groupBy is null ? default : Look.Groups(sorted, b => groupBy switch
        {
            "month" => (b.Date.Length >= 7 ? b.Date[..7] : "unknown", null),
            "status" => (Club.StateOf(b), null),
            "way" => (Club.WayOf(b), null),
            _ => club.HostKey(b),
        }, inOrder: groupBy == "month", page: page.OfGroups);

        return new
        {
            total = sorted.Count,
            // Declined and cancelled ones that would fit too: whoever looks for one of them should hear that it is there.
            calledOff = status == Planned ? whatever.Count - sorted.Count : (int?)null,
            page = page.Number,
            items = page.Items(sorted, b => Show(club, b, Takers.Of(club, b, couldTake))),
            groups,
            moreGroups,
        };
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
            _ => throw new Refusal("unknown_choice", $"There is no colleague with the id \"{Look.Start(id, 60)}\". Give an id, \"me\" or \"nobody\"."),
        };
    }

    /// <summary>Who could take a meeting. Null once it cannot change hands any more.</summary>
    /// <param name="HostAgainst">What speaks against the one who has it.</param>
    /// <param name="Others">Who else is there and free then, and meets this way.</param>
    /// <param name="WhyNot">What speaks against the rest of the team: "nobody could" alone leaves whoever reads it without a next step. Null when there is no rest.</param>
    /// <param name="Team">Everybody who takes meetings, with what speaks against them.</param>
    public sealed record Takers(string? HostAgainst, IReadOnlyList<string> Others, IReadOnlyList<Takers.No>? WhyNot, IReadOnlyList<(MeetingHost Host, string? Against)> Team)
    {
        public sealed record No(string Name, string Against);

        public static Takers? Of(Club club, MeetingBooking b, WhoCouldTake couldTake)
        {
            if (!b.HoldsSlot() || club.IsOver(b)) return null;
            var team = couldTake(b);
            var (has, rest) = (team.Where(who => who.Host.Id == b.HostId).ToList(), team.Where(who => who.Host.Id != b.HostId).ToList());
            var no = rest.Where(who => who.Against is not null).Select(who => new No(who.Host.Name, who.Against!)).ToList();
            return new(has.Count > 0 ? has[0].Against : string.IsNullOrEmpty(b.HostId) ? null : "does not take meetings any more",
                rest.Where(who => who.Against is null).Select(who => who.Host.Name).ToList(), no.Count > 0 ? no : null, team);
        }
    }

    private static object Show(Club club, MeetingBooking b, Takers? takers) => new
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
        hostAgainst = takers?.HostAgainst,
        couldTake = takers?.Others,
        whyNot = takers?.WhyNot,
        toDo = club.ToDo(b),
        language = b.Language,
        isMember = club.PersonOf(b).Accounts.Count > 0,
        whyMember = club.PersonOf(b).WhyAMember(b),
        memberName = club.PersonOf(b).MemberName(b),
        onWaitlist = club.PersonOf(b).Entries.Count > 0,
        asked = Look.Moment(b.CreatedAt),
        crm = club.CrmWords(b),
        strangers = new { place = Look.Text(b.Place), message = Look.Text(b.Message) is { } message ? Look.Start(message, 200) : null },
    };
}
