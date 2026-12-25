using System.Diagnostics.CodeAnalysis;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>How somebody is reached, as Claude may correct it. What a row does not have, or not for this, is null.</summary>
public sealed record Contact(
    string FirstName, string LastName, string Phone, string City, string? Email = null, string? Country = null, string? Language = null, string? MembershipStarts = null)
{
    private const int MaxPlace = 100;

    public static Contact Of(Member m) =>
        new(m.FirstName, m.LastName, m.Phone, m.City, Country: m.Country, Language: m.PreferredLanguage, MembershipStarts: Club.MembershipStarts(m));

    public static Contact Of(Applicant a) => new(a.FirstName, a.LastName, a.Phone, a.City, Email: a.Email);

    /// <summary>This with what was said, or null when that changes nothing. Refuses what cannot be true, and what was said of an older version.</summary>
    public Contact? With(ChangeContactRequest said, string version)
    {
        var (member, applicant) = (said as ChangeMemberContactRequest, said as ChangeApplicantContactRequest);
        var after = new Contact(
            Line("a name", FirstName, said.FirstName, MeetingRules.MaxNameLength),
            Line("a name", LastName, said.LastName, MeetingRules.MaxNameLength),
            Line("a phone number", Phone, said.Phone, MeetingRules.MaxPhoneLength, MeetingRules.IsPhone),
            Line("a city", City, said.City, MaxPlace),
            Line("an email address", Email, applicant?.Email, MeetingRules.MaxEmailLength, MeetingRules.IsEmail),
            Line("a country", Country, member?.Country, MaxPlace),
            Look.Choice("language", member?.Language, "fr", "en") ?? Language,
            Start(member?.MembershipStarts) ?? MembershipStarts);

        if (after == this) return null;
        if (after.FirstName.Length + after.LastName.Length == 0) throw new Refusal("invalid_contact", "A name is needed.");
        if (applicant is not null && after.Email!.Length + after.Phone.Length == 0) throw new Refusal("invalid_contact", "An email address or a phone number is needed.");
        if (version != (said.Version ?? "")) throw new Refusal("changed", "Somebody changed this in the meantime. Look at it again first.", StatusCodes.Status409Conflict);
        return after;
    }

    public void Put(Member m)
    {
        (m.FirstName, m.LastName, m.Phone, m.City, m.Country, m.PreferredLanguage) = (FirstName, LastName, Phone, City, Country!, Language!);
        m.MembershipStartUndetermined = MembershipStarts == Club.ToBeConfirmed;
        m.MembershipStartDate = MembershipStarts is Club.ToBeConfirmed or Club.NotRecorded ? "" : MembershipStarts!;
        m.UpdatedAt = DateTime.UtcNow.ToString("o");
    }

    public void Put(Applicant a)
    {
        (a.FirstName, a.LastName, a.Phone, a.City, a.Email) = (FirstName, LastName, Phone, City, Email!);
        a.UpdatedAt = DateTime.UtcNow.ToString("o");
    }

    [return: NotNullIfNotNull(nameof(now))]
    private static string? Line(string what, string? now, string? said, int most, Func<string, bool>? valid = null)
    {
        if (said is null || said == now) return now;
        var line = MeetingRules.OneLine(said);
        return line.Length == 0 || (line.Length <= most && (valid is null || valid(line)))
            ? line
            : throw new Refusal("invalid_contact", $"This cannot be {what}: \"{Look.Start(line, 60)}\".");
    }

    private static string? Start(string? said)
    {
        if (string.IsNullOrWhiteSpace(said)) return null;
        if (MeetingCalendar.TryParseDate(said, out var day) && day.Year is >= 2000 and <= 2100) return MeetingCalendar.FormatDate(day);
        return new[] { Club.ToBeConfirmed, Club.NotRecorded }.FirstOrDefault(word => word == Look.Plain(said))
            ?? throw new Refusal("invalid_contact", $"A membership starts on a day, as yyyy-MM-dd, or it is \"{Club.ToBeConfirmed}\" or \"{Club.NotRecorded}\".");
    }
}
