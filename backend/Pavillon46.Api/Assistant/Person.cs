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

    private sealed record Row(object Of, string Email, string Phone, string Name);

    /// <summary>
    /// Rows are one person when they have the same e-mail address, or the same phone number and the same name. A row
    /// without an address (a member can refer somebody by phone only) belongs to whoever has its number, if that is one
    /// person: a family can share a phone.
    /// </summary>
    internal static Dictionary<object, Person> Together(Club club)
    {
        static Row Of(object row, string email, string phone, string first, string last) =>
            new(row, Look.Plain(email), PhoneKey(phone), Look.Plain($"{first} {last}"));
        var rows = club.Members.Select(m => Of(m, m.Email, m.Phone, m.FirstName, m.LastName))
            .Concat(club.Applicants.Select(a => Of(a, a.Email, a.Phone, a.FirstName, a.LastName)))
            .Concat(club.Meetings.Select(b => Of(b, b.Email, b.Phone, b.FirstName, b.LastName)))
            .ToList();

        // Each row points to another one of the same person, and the first of them to itself.
        var same = Enumerable.Range(0, rows.Count).ToArray();
        int First(int row) => same[row] == row ? row : same[row] = First(same[row]);
        void Join(Func<Row, string> key)
        {
            foreach (var group in Enumerable.Range(0, rows.Count).Where(i => key(rows[i]).Length > 0).GroupBy(i => key(rows[i])))
                foreach (var row in group) same[First(row)] = First(group.First());
        }

        Join(row => row.Email);
        Join(row => row.Phone.Length > 0 ? $"{row.Phone} {row.Name}" : "");
        var byPhone = Enumerable.Range(0, rows.Count).Where(i => rows[i].Email.Length > 0).ToLookup(i => rows[i].Phone, First);
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Email.Length == 0 && rows[i].Phone.Length > 0 && byPhone[rows[i].Phone].Distinct().ToList() is [var one]) same[First(i)] = First(one);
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
