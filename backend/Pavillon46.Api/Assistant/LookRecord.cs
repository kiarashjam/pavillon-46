using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>
/// One record with everything that belongs to it. A person's is their whole file, whichever of their rows was opened.
/// Never here: the notes about a member and the reference of their contract.
/// </summary>
public static class LookRecord
{
    private const int MaxRelated = 30;
    private const int MaxHistory = 20;

    /// <summary>Null when there is no such record.</summary>
    public static async Task<object?> OfAsync(Club club, string kind, string id, Func<Task<WhoCouldTake>> couldTake)
    {
        T? One<T>(IEnumerable<T> rows, Func<T, string> idOf) where T : class =>
            rows.FirstOrDefault(row => string.Equals(idOf(row), id, StringComparison.OrdinalIgnoreCase));

        return Look.Choice("kind", kind, "member", "applicant", "meeting", "newsletter", "colleague") switch
        {
            "member" => One(club.Members, m => m.Id) is { } member ? OfMember(club, member) : null,
            "applicant" => One(club.Applicants, a => a.Id) is { } entry ? OfApplicant(club, entry) : null,
            "meeting" => One(club.Meetings, b => b.Id) is { } meeting ? OfMeeting(club, meeting, LookMeetings.Takers.Of(club, meeting, await couldTake())) : null,
            "newsletter" => One(club.Newsletters, n => n.Id) is { } newsletter ? OfNewsletter(club, newsletter) : null,
            "colleague" => One(club.Admins, a => a.Id) is { } admin ? OfColleague(club, admin) : null,
            _ => null,
        };
    }

    private static object OfMember(Club club, Member m)
    {
        var person = club.PersonOf(m);
        var freeMonths = club.FreeMonths(m);
        return Answer(club, m, m.Status, person,
            facts: new
            {
                city = Look.Text(m.City),
                country = Look.Text(m.Country),
                language = m.PreferredLanguage,
                accountSince = Look.Day(m.CreatedAt),
                membershipStarts = Club.MembershipStarts(m),
                lastSignIn = Look.Moment(m.LastLoginAt) ?? "never",
                newsletters = m.NewsletterOptOut ? "off" : "on",
                referredBy = Look.Text(string.Join(", ", person.BroughtBy.Select(club.ReferrerName).Where(name => name is not null).Distinct())),
                referralCode = Look.Text(m.ReferralCode),
                peopleReferred = club.ReferredBy(m).Count(),
                // What the member reads in their portal. The console counts apart, and the two can differ.
                freeMonths,
                freeMonthsInConsole = m.SuccessfulReferrals == freeMonths ? (int?)null : m.SuccessfulReferrals,
            },
            strangers: new
            {
                waitlistMessage = Newest(person.BroughtBy.Concat(person.Entries.Where(a => string.IsNullOrEmpty(a.ReferrerMemberId))).Where(a => Person.MayBeOne(a, m)), a => a.CreatedAt, a => Look.Theirs(a.Message)),
                meetingMessage = Newest(person.Meetings.Where(b => Person.MayBeOne(b, m)), b => b.CreatedAt, b => b.Message),
            },
            contact: Contact.Of(m),
            version: m.UpdatedAt);
    }

    private static object OfApplicant(Club club, Applicant a)
    {
        var person = club.PersonOf(a);
        return Answer(club, a, a.Status, person,
            facts: new
            {
                city = Look.Text(a.City),
                language = a.PreferredLanguage,
                joinedWaitlist = Look.Day(a.CreatedAt),
                waitingDays = club.WaitingDays(a),
                referredBy = club.ReferrerName(a),
                // One more with this entry, once it is accepted.
                referrerFreeMonths = club.Referrer(a) is { } by ? club.FreeMonths(by) : (int?)null,
                waitlistEntries = person.Entries.Count,
                isMember = person.Accounts.Count > 0,
                whyMember = person.WhyAMember(a),
                memberName = person.MemberName(a),
                applicationCode = Look.Text(a.ApplicationCode),
            },
            strangers: new { message = Look.Theirs(a.Message) },
            contact: Contact.Of(a),
            version: a.UpdatedAt);
    }

    private static object OfMeeting(Club club, MeetingBooking b, LookMeetings.Takers? takers)
    {
        var person = club.PersonOf(b);
        var colleague = club.Admins.Where(a => a.Id == b.HostId);
        return Answer(club, b, Club.StateOf(b),
            emails: Different(new[] { b.Email }),
            phones: Different(new[] { b.Phone }),
            facts: new
            {
                date = b.Date,
                time = b.Time,
                minutes = b.DurationMinutes,
                way = Club.WayOf(b),
                host = club.HostName(b),
                hostAgainst = takers?.HostAgainst,
                couldTake = takers?.Others,
                whyNot = takers?.WhyNot,
                neverAnswered = club.NeverAnswered(b) ? true : (bool?)null,
                toDo = club.ToDo(b),
                language = b.Language,
                asked = Look.Moment(b.CreatedAt),
                cameFrom = b.FromInvitation() ? "an invitation" : b.ViaBookingLink ? "a booking link" : "the public page",
                crm = club.CrmWords(b),
                isMember = person.Accounts.Count > 0,
                whyMember = person.WhyAMember(b),
                memberName = person.MemberName(b),
            },
            strangers: new { place = Look.Text(b.Place), message = Look.Text(b.Message) },
            related: person.Rows.Where(row => row != b).Concat(colleague).Select(club.CardOf),
            happened: new[] { b },
            team: takers?.Team.Select(who => new { id = who.Host.Id, name = who.Host.Name, takesIt = who.Host.Id == b.HostId ? true : (bool?)null, against = who.Against }));
    }

    private static object OfNewsletter(Club club, Newsletter n)
    {
        var sends = Club.SendsOf(n).ToList();
        var last = sends.FirstOrDefault();
        // Whom it did not reach get it once more on their own: that and the send before are one.
        var tries = sends.TakeWhile(Club.IsSecondTry).Count() + 1;
        return Answer(club, n, n.Status,
            facts: new
            {
                titleEn = n.TitleEn,
                titleFr = n.TitleFr,
                tag = Look.Text(n.Tag),
                madeBy = club.AdminName(n.CreatedByAdminId),
                published = Look.Day(n.PublishedAt),
                lastSent = Look.Day(last?.SentAt),
                receivedBy = last is null ? (int?)null : sends.Take(tries).Sum(send => send.Sent),
                failed = last?.Failed,
                hasCover = !string.IsNullOrWhiteSpace(n.CoverImageUrl),
                wouldGoTo = club.Members.Count(m => NewsletterSender.IsEligibleRecipient(m, out _)),
            },
            text: new { en = n.BodyEn, fr = n.BodyFr },
            happened: new[] { n },
            version: n.UpdatedAt);
    }

    // The name and what they do with guests: nothing else about a colleague.
    private static object OfColleague(Club club, Admin a)
    {
        var meetings = club.Meetings.Where(b => b.HostId == a.Id && b.HoldsSlot() && !club.IsOver(b)).ToList();
        return Answer(club, a, a.IsActive() ? "active" : "inactive",
            facts: new { meetingsToCome = meetings.Count(b => b.IsBooked()), requestsToAnswer = meetings.Count(b => b.IsRequested()) },
            related: meetings.Select(club.CardOf));
    }

    /// <summary>A person's file: their other rows, who referred them and whom they referred, and all that happened.</summary>
    /// <remarks>
    /// emails and phones are what this row and the person's accounts say. What was typed with their other rows stands apart, with
    /// where, except of a row under another first name: anybody can type a member's address on the public page. contact is what
    /// this one row says, which is what can be corrected.
    /// </remarks>
    private static object Answer(Club club, object row, string state, Person person, object facts, object strangers, Contact contact, string? version)
    {
        var rows = person.Rows.OrderByDescending(r => r == row).ToList();
        var theirs = rows.Where(r => r == row || r is Member && Person.MayBeOne(r, row)).ToList();
        var typed = person.TypedElsewhere(row);
        var referrers = person.Entries.Where(a => club.Referrer(a) is not null)
            .Select(a => club.CardOf(club.Referrer(a)!) with { Detail = $"referred them, {a.Status}", Date = Look.Day(a.AsReferred?.ReferredAt ?? a.CreatedAt) });
        var referred = person.Accounts.SelectMany(club.ReferredBy).Select(a => club.CardOf(a) with { Detail = $"referred by them, {a.Status}" });
        return Answer(club, row, state, facts, strangers,
            emails: Different(theirs.Select(r => r switch { Member m => m.Email, Applicant a => a.Email, _ => null })),
            phones: Different(theirs.Select(r => r switch { Member m => m.Phone, Applicant a => a.Phone, _ => null })),
            typedElsewhere: typed.Count > 0 ? typed : null,
            related: rows.Skip(1).Select(club.CardOf).Concat(referrers).Concat(referred),
            happened: rows,
            contact: contact,
            version: version);
    }

    private static object Answer(Club club, object row, string state, object facts, object? strangers = null, IEnumerable<string>? emails = null, IEnumerable<string>? phones = null,
        object? typedElsewhere = null, IEnumerable<Card>? related = null, IEnumerable<object>? happened = null, object? text = null, object? team = null, Contact? contact = null, string? version = null)
    {
        var card = club.CardOf(row);
        var cards = (related ?? Enumerable.Empty<Card>()).OrderByDescending(c => c.Date, StringComparer.Ordinal).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        var history = (happened ?? Enumerable.Empty<object>()).SelectMany(club.Happened).OrderByDescending(h => h.When).ToList();
        return new
        {
            kind = card.Kind,
            id = card.Id,
            title = card.Title,
            state,
            emails,
            phones,
            typedElsewhere,
            contact,
            facts,
            strangers,
            text,
            team,
            related = cards.Take(MaxRelated),
            moreRelated = cards.Count > MaxRelated ? cards.Count - MaxRelated : (int?)null,
            history = history.Take(MaxHistory).Select(h => new { when = Look.Moment(h.When), what = h.What, who = h.Who, text = h.Text }),
            moreHistory = history.Count > MaxHistory ? history.Count - MaxHistory : (int?)null,
            version,
        };
    }

    private static string? Newest<T>(IEnumerable<T> rows, Func<T, string> when, Func<T, string?> said) =>
        rows.Where(row => Look.Text(said(row)) is not null).OrderByDescending(when, StringComparer.Ordinal).Select(row => Look.Text(said(row))).FirstOrDefault();

    private static List<string> Different(IEnumerable<string?> texts) =>
        texts.Where(text => !string.IsNullOrWhiteSpace(text)).Select(text => text!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
