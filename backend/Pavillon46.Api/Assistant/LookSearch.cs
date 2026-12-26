using System.Globalization;
using Assistant.Search;
using Pavillon46.Api.Models;

namespace Pavillon46.Api.Assistant;

/// <summary>
/// Finds records by what somebody said, also when it is spelt as it sounds. Search.cs does the matching; this says what is
/// read: never the notes about a member, a contract reference or a secret. The rows are read anew each time, as on every page
/// of the console, and nothing is kept.
/// </summary>
public static class LookSearch
{
    private static readonly string[] Kinds = { "colleague", "member", "applicant", "meeting", "newsletter" };

    // How much a hit in a field counts: SearchField says what the numbers mean.
    private const double Name = 1, Email = 0.9, Exactly = 0.85, Fact = 0.75, Running = 0.6;

    public static object Of(Club club, LookSearchRequest ask)
    {
        var words = Look.Wordings(ask.Words);
        if (words.Count == 0) throw new Refusal("invalid_words", "Say in words what to look for.");
        // A kind that only our other systems have is no mistake: "looked" says what was searched.
        var asked = (ask.Kinds ?? Array.Empty<string>()).Select(kind => Look.Choice("kind", kind, SearchIndex.Kinds.ToArray())).OfType<string>().ToList();
        var looked = Kinds.Where(kind => asked.Count == 0 || asked.Contains(kind)).ToList();

        var answer = IndexOf(club, looked).Find(words, Look.Take(ask.Take ?? 10));
        return new
        {
            found = answer.Found.Select(hit => new
            {
                kind = hit.Kind,
                id = hit.Id,
                title = hit.Title,
                detail = hit.Detail,
                date = hit.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                fit = hit.Fit,
                score = hit.Score,
                matched = hit.Matched,
                quote = hit.Quote,
            }),
            counts = answer.Counts,
            words = answer.Words,
            looked,
        };
    }

    /// <summary>For the words that narrow a list: the ids of its rows that surely fit, so that a word means there what it means here. Null when nothing was said.</summary>
    /// <param name="field">Only by this one, such as "city".</param>
    public static HashSet<string>? Fitting(Club club, string kind, string[]? words, string? field = null) =>
        Look.Wordings(words) is { Count: > 0 } said ? IndexOf(club, new[] { kind }, field).Fitting(said) : null;

    private static SearchIndex IndexOf(Club club, IReadOnlyCollection<string> kinds, string? field = null) =>
        new(Records(club).Where(record => kinds.Contains(record.Kind))
            .Select(record => field is null ? record : record with { Fields = record.Fields.Where(f => f.Name == field).ToList(), Phones = null }).ToList());

    private static IEnumerable<SearchRecord> Records(Club club)
    {
        SearchRecord Record(object row, string? phone, params SearchField[] fields)
        {
            var card = club.CardOf(row);
            // One entry without a day must not stop the search in all the others.
            return new(card.Kind, card.Id, card.Title, card.Detail, fields, new[] { phone }, Date: DateTime.TryParse(card.Date, CultureInfo.InvariantCulture, out var day) ? day : null);
        }
        // As one word: "P46-7KQ" has to fit whole, not by its first half.
        static SearchField Code(string code) => new("code", code.Replace("-", ""), Exactly);

        foreach (var m in club.Members)
            yield return Record(m, m.Phone, new("name", $"{m.FirstName} {m.LastName}", Name), new("email", m.Email, Email), new("city", m.City, Fact), Code(m.ReferralCode));
        foreach (var a in club.Applicants)
            yield return Record(a, a.Phone, new("name", $"{a.FirstName} {a.LastName}", Name), new("email", a.Email, Email), new("city", a.City, Fact), Code(a.ApplicationCode),
                new("referred by", club.ReferrerName(a), Fact), new("message", Look.Theirs(a.Message), Running));
        foreach (var b in club.Meetings)
            yield return Record(b, b.Phone, new("name", $"{b.FirstName} {b.LastName}", Name), new("email", b.Email, Email), new("place", b.Place, Fact), new("with", club.HostName(b), Running), new("message", b.Message, Running));
        foreach (var n in club.Newsletters)
            yield return Record(n, null, new("title", n.TitleEn, Exactly), new("title", n.TitleFr, Exactly), new("tag", n.Tag, Fact), new("text", n.BodyEn, Running), new("text", n.BodyFr, Running));
        foreach (var admin in club.Admins.Where(a => a.IsActive()))
            yield return Record(admin, null, new SearchField("name", club.CardOf(admin).Title, Name));
    }
}
