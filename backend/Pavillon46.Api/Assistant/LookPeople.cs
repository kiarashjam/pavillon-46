using Pavillon46.Api.Models;

namespace Pavillon46.Api.Assistant;

/// <summary>
/// Members and the waitlist as one list, filtered, grouped and paged. Its rows are accounts and waitlist entries, and one
/// person can have several: so the answer also says how many different people they are.
/// </summary>
public static class LookPeople
{
    private static readonly string[] MemberStates = { "active", "inactive", "suspended" };
    // "waiting" is pending or reviewing: everybody without an answer.
    private static readonly string[] WaitlistStates = { "pending", "reviewing", "accepted", "declined", "waiting" };
    private static readonly string[] AboutAnybody = { "referred", "not_referred", "several_entries" };
    private static readonly string[] AboutMembers = { "newsletter_off", "never_signed_in", "start_unknown" };

    /// <summary>An account or a waitlist entry, whichever of the two is not null.</summary>
    private sealed record Row(Member? Member, Applicant? Entry, Person Person)
    {
        public object Of => (object?)Member ?? Entry!;
        public string Id => Member?.Id ?? Entry!.Id;
        public string Status => Member?.Status ?? Entry!.Status;
        public string Language => Member?.PreferredLanguage ?? Entry!.PreferredLanguage;
        public string CreatedAt => Member?.CreatedAt ?? Entry!.CreatedAt;
        public string? City => Look.Text(Member?.City ?? Entry?.City);
        public string SortName => Look.Plain(Member is { } m ? $"{m.LastName} {m.FirstName}" : $"{Entry!.LastName} {Entry.FirstName}");

        /// <summary>The entry that says who referred them, for a member the one that brought them.</summary>
        public Applicant? Referral { get; } = Entry is null ? Person.BroughtBy.FirstOrDefault() : string.IsNullOrEmpty(Entry.ReferrerMemberId) ? null : Entry;
    }

    public static object Of(Club club, LookPeopleRequest ask)
    {
        var group = Look.Choice("group", ask.Group, "members", "waitlist", "both") ?? "both";
        var status = Look.Choice("status", ask.Status, group switch { "members" => MemberStates, "waitlist" => WaitlistStates, _ => MemberStates.Concat(WaitlistStates).ToArray() });
        var only = Look.Choice(group == "waitlist" ? "filter for the waitlist" : "filter", ask.Only, group == "waitlist" ? AboutAnybody : AboutAnybody.Concat(AboutMembers).ToArray());
        var groupBy = Look.Choice("way to group", ask.GroupBy, "month", "status", "language", "referrer");
        var sort = Look.Choice("way to sort", ask.Sort, "newest", "oldest", "name");
        if (ask.WaitingLongerThanDays < 0) throw new Refusal("invalid_range", "waitingLongerThanDays must be 0 or more.");
        if (ask.WaitingLongerThanDays is not null && group == "members") throw new Refusal("unknown_choice", "Members are not waiting: ask for the waitlist.");
        var (days, page) = (Look.Days(ask.From, ask.To), Look.Page.Of(ask, groupBy is not null));
        // Which rows fit the words, or null when nothing was said.
        Func<Row, bool>? Fitting(string? field = null)
        {
            var (members, entries) = (LookSearch.Fitting(club, "member", ask.Words, field), LookSearch.Fitting(club, "applicant", ask.Words, field));
            return members is null || entries is null ? null : row => (row.Member is null ? entries : members).Contains(row.Id);
        }

        var whoever = (group == "waitlist" ? Enumerable.Empty<Member>() : club.Members).Select(m => new Row(m, null, club.PersonOf(m)))
            .Concat((group == "members" ? Enumerable.Empty<Applicant>() : club.Applicants).Select(a => new Row(null, a, club.PersonOf(a))))
            .Where(row => status is null || row.Status == status || status == "waiting" && row.Status is "pending" or "reviewing")
            .Where(row => ask.WaitingLongerThanDays is not { } most || row.Entry is { } entry && club.WaitingDays(entry) > most)
            .Where(row => only switch
            {
                "referred" => row.Referral is not null,
                "not_referred" => row.Referral is null,
                "several_entries" => row.Person.Entries.Count > 1,
                "newsletter_off" => row.Member is { NewsletterOptOut: true },
                "never_signed_in" => row.Member is { } m && string.IsNullOrEmpty(m.LastLoginAt),
                "start_unknown" => row.Member is { } m && string.IsNullOrEmpty(m.MembershipStartDate),
                _ => true,
            })
            .Where(row => days.Has(Look.DayOf(row.CreatedAt))).ToList();
        var rows = Fitting() is { } fits ? whoever.Where(fits) : whoever;
        // Whoever asks for a town should know how many never said where they are from.
        var isTown = Fitting("city") is { } from && whoever.Any(from);

        var sorted = (sort switch
        {
            "oldest" => rows.OrderBy(row => row.CreatedAt, StringComparer.Ordinal),
            "name" => rows.OrderBy(row => row.SortName, StringComparer.Ordinal),
            _ => rows.OrderByDescending(row => row.CreatedAt, StringComparer.Ordinal),
        }).ThenBy(row => row.Id, StringComparer.Ordinal).ToList();

        var (groups, moreGroups) = groupBy is null ? default : Look.Groups(sorted, row => groupBy switch
        {
            "month" => (Look.Day(row.CreatedAt)?[..7] ?? "unknown", null),
            "status" => (row.Status, null),
            "language" => (row.Language, null),
            _ => row.Referral is { } by ? club.ReferrerKey(by) : Club.NotReferred,
        }, inOrder: groupBy == "month", page: page.OfGroups);

        return new
        {
            total = sorted.Count,
            differentPeople = sorted.Select(row => row.Person).Distinct().Count(),
            townUnknown = isTown ? new { count = whoever.Count(row => row.City is null), of = whoever.Count } : null,
            page = page.Number,
            items = page.Items(sorted, row => Show(club, row)),
            groups,
            moreGroups,
        };
    }

    private static object Show(Club club, Row row)
    {
        var card = club.CardOf(row.Of);
        return new
        {
            kind = card.Kind,
            id = card.Id,
            name = card.Title,
            email = Look.Text(row.Member?.Email ?? row.Entry?.Email),
            phone = Look.Text(row.Member?.Phone ?? row.Entry?.Phone),
            city = row.City,
            status = row.Status,
            language = row.Language,
            since = card.Date,
            waitingDays = row.Entry is { } waiting ? club.WaitingDays(waiting) : null,
            referredBy = row.Referral is { } by ? club.ReferrerName(by) : null,
            waitlistEntries = row.Person.Entries.Count,
            isMember = row.Entry is null ? (bool?)null : row.Person.Accounts.Count > 0,
            whyMember = row.Person.WhyAMember(row.Of),
            memberName = row.Person.MemberName(row.Of),
            peopleReferred = row.Member is { } m ? club.ReferredBy(m).Count() : (int?)null,
            freeMonths = row.Member is { } earned ? club.FreeMonths(earned) : (int?)null,
            newsletters = row.Member is null ? null : row.Member.NewsletterOptOut ? "off" : "on",
            lastSignIn = row.Member is null ? null : Look.Moment(row.Member.LastLoginAt) ?? "never",
            membershipStarts = row.Member is { } member ? Club.MembershipStarts(member) : null,
            strangers = Look.Theirs(row.Entry?.Message) is { } message ? new { message = Look.Start(message, 200) } : null,
        };
    }
}
