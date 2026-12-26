using System.Text.RegularExpressions;
using Pavillon46.Api.Models;

namespace Pavillon46.Api.Assistant;

/// <summary>
/// The site keeps rows, not people: somebody can have an account, several waitlist entries (one for each member who
/// referred them) and meetings. This is all of one person.
/// </summary>
public sealed class Person
{
    public List<Member> Accounts { get; } = new();
    public List<Applicant> Entries { get; } = new();
    public List<MeetingBooking> Meetings { get; } = new();

    public IEnumerable<object> Rows => Accounts.Concat<object>(Entries).Concat(Meetings);

    /// <summary>
    /// The referrals that brought them to the club, the accepted ones first and else all from before their account:
    /// somebody can also be referred who is a member already, and that brought nobody.
    /// </summary>
    public IEnumerable<Applicant> BroughtBy
    {
        get
        {
            var referrals = Entries.Where(a => !string.IsNullOrEmpty(a.ReferrerMemberId)).ToList();
            if (Accounts.Count == 0) return referrals;
            var since = Accounts.Min(m => Look.At(m.CreatedAt));
            return referrals.Any(a => a.Status == "accepted") ? referrals.Where(a => a.Status == "accepted")
                : referrals.Where(a => !(Look.At(a.AsReferred?.ReferredAt ?? a.CreatedAt) > since));
        }
    }

    private sealed record Row(object Of, string Email, string Phone, string Name);

    private static Row Read(object row)
    {
        Row With(string email, string phone, string first, string last) => new(row, Look.Plain(email), PhoneKey(phone), Look.Plain($"{first} {last}"));
        return row switch
        {
            Member m => With(m.Email, m.Phone, m.FirstName, m.LastName),
            Applicant a => With(a.Email, a.Phone, a.FirstName, a.LastName),
            MeetingBooking b => With(b.Email, b.Phone, b.FirstName, b.LastName),
            _ => throw new ArgumentException($"{row.GetType().Name} is not about a person.", nameof(row)),
        };
    }

    /// <summary>Whether two rows can be one person by their first names, as "J. Favre" and "Julien Favre". Emma and Marc cannot, and Jean and Jeanne neither.</summary>
    internal static bool MayBeOne(object one, object other) => MayBeOne(Read(one), Read(other));

    private static bool MayBeOne(Row one, Row other)
    {
        var (a, b) = (FirstName(one), FirstName(other));
        return a == b || Math.Min(a.Length, b.Length) <= 1 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal));
    }

    private static string FirstName(Row row) => row.Name.Split(' ', '.', '-')[0];

    /// <summary>
    /// What a row has in common with the account of its person, and what is not the same: on the public page anybody can type
    /// a member's address. Whoever is asked "is it really them?" has to see both. Null without an account, and for an account.
    /// </summary>
    public string? WhyAMember(object row)
    {
        if (Nearest(row) is not var (_, same, other)) return null;
        if (same.Count == 0) return "only another entry of theirs has an account's e-mail address or phone number";
        return $"same {Look.Joined(same)}{(other.Count == 0 ? "" : $", but another {Look.Joined(other)}")}";
    }

    /// <summary>Whose account that is, when it has another name than the row: two people can share an address.</summary>
    public string? MemberName(object row) =>
        Nearest(row) is var (account, _, other) && other.Contains("name") ? Look.Text($"{account.FirstName} {account.LastName}") : null;

    /// <summary>The account that a row has the most in common with.</summary>
    private (Member Account, List<string> Same, List<string> Other)? Nearest(object row)
    {
        if (Accounts.Count == 0 || row is Member) return null;
        var one = Read(row);
        return Accounts.Select(m => AsIn(one, m)).MaxBy(said => said.Same.Count);
    }

    private static (Member Account, List<string> Same, List<string> Other) AsIn(Row row, Member member)
    {
        var (account, same, other) = (Read(member), new List<string>(), new List<string>());
        foreach (var (what, here, there) in new[] { ("e-mail address", row.Email, account.Email), ("phone number", row.Phone, account.Phone), ("name", Spelt(row.Name), Spelt(account.Name)) })
            if (here.Length > 0 && there.Length > 0) (here == there ? same : other).Add(what);
        // A name alone proves nothing: many people have the same.
        return same is ["name"] ? (member, new(), other) : (member, same, other);
    }

    /// <summary>A name as it is compared, however somebody types it: "O’Brien" as "O'Brien", "Jean-Pierre" as "Jean Pierre", "Jürg" as "Juerg", and the last name first or not.</summary>
    private static string Spelt(string name)
    {
        var letters = Regex.Replace(name, "['’‘ʼ´`]", "").Replace("ß", "ss").Replace("ae", "a").Replace("oe", "o").Replace("ue", "u");
        return string.Join(' ', Regex.Matches(letters, @"[\p{L}\p{N}]+").Select(word => word.Value).Order(StringComparer.Ordinal));
    }

    /// <summary>What was typed with another entry of the same person, and stands neither in this row nor in an account.</summary>
    /// <param name="Where">Where it was typed: "meeting request of 2026-12-23".</param>
    public sealed record Typed(string Where, string? Email, string? Phone);

    /// <inheritdoc cref="Typed"/>
    public IReadOnlyList<Typed> TypedElsewhere(object row)
    {
        var known = Accounts.Append(row).Select(Read).ToList();
        var (emails, phones) = (known.Select(k => k.Email).ToHashSet(), known.Select(k => k.Phone).ToHashSet());
        return Rows.Where(r => r is not Member && r != row && MayBeOne(r, row)).Select(r =>
        {
            var (its, (where, email, phone)) = (Read(r), r switch
            {
                Applicant a => ($"entry on the waitlist of {Look.Day(a.CreatedAt)}", a.Email, a.Phone),
                MeetingBooking b => ($"meeting request of {Look.Day(b.CreatedAt)}", b.Email, b.Phone),
                _ => ("", "", ""),
            });
            // Of two entries with the same number the first says it.
            return new Typed(where, emails.Add(its.Email) ? Look.Text(email) : null, phones.Add(its.Phone) ? Look.Text(phone) : null);
        }).Where(typed => typed.Email is not null || typed.Phone is not null).ToList();
    }

    /// <summary>
    /// Rows are one person when they have the same phone number and the same name, or the same e-mail address. A row
    /// without an address (a member can refer somebody by phone only) belongs to whoever has its number, if that is one
    /// person and the first names fit: a family can share a phone.
    /// </summary>
    internal static Dictionary<object, Person> Together(Club club)
    {
        var rows = club.Members.Concat<object>(club.Applicants).Concat(club.Meetings).Select(Read).ToList();

        // Each row points to another one of the same person, and the first of them to itself.
        var same = Enumerable.Range(0, rows.Count).ToArray();
        int First(int row) => same[row] == row ? row : same[row] = First(same[row]);
        var account = rows.Select(row => row.Of is Member).ToArray();
        // Two accounts are one person only by what they say themselves. A meeting that somebody booked with their own number
        // and the address of somebody else does not make one person of the two.
        void Same(int x, int y)
        {
            var (a, b) = (First(x), First(y));
            if (a == b || account[a] && account[b] && !(rows[x].Of is Member && rows[y].Of is Member)) return;
            same[a] = b;
            account[b] |= account[a];
        }
        void Join(Func<Row, string> key)
        {
            foreach (var group in Enumerable.Range(0, rows.Count).Where(i => key(rows[i]).Length > 0).GroupBy(i => key(rows[i])))
                foreach (var row in group) Same(row, group.First());
        }

        Join(row => row.Phone.Length > 0 ? $"{row.Phone} {row.Name}" : "");
        Join(row => row.Email);
        var byPhone = Enumerable.Range(0, rows.Count).Where(i => rows[i].Email.Length > 0).ToLookup(i => rows[i].Phone);
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Email.Length == 0 && rows[i].Phone.Length > 0
                && byPhone[rows[i].Phone].GroupBy(First).ToList() is [var one] && one.Any(j => MayBeOne(rows[i], rows[j]))) Same(i, one.Key);
        }

        var people = Enumerable.Range(0, rows.Count).Select(First).Distinct().ToDictionary(first => first, _ => new Person());
        var found = new Dictionary<object, Person>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < rows.Count; i++)
        {
            var person = found[rows[i].Of] = people[First(i)];
            if (rows[i].Of is Member member) person.Accounts.Add(member);
            else if (rows[i].Of is Applicant entry) person.Entries.Add(entry);
            else if (rows[i].Of is MeetingBooking meeting) person.Meetings.Add(meeting);
        }
        return found;
    }

    /// <summary>The last nine digits: "+41 79 000 00 61" and "079 000 00 61" are one number. Empty when there are too few to tell.</summary>
    private static string PhoneKey(string? phone)
    {
        var digits = Look.Digits(phone);
        return digits.Length < 7 ? "" : digits[^Math.Min(9, digits.Length)..];
    }
}
