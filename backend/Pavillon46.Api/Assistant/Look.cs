using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>Something that cannot be done as it was asked. <see cref="AnswersRefusalsAttribute"/> says so, in these words.</summary>
public sealed class Refusal : Exception
{
    public Refusal(string errorType, string message, int status = StatusCodes.Status400BadRequest) : base(message) => (ErrorType, Status) = (errorType, status);

    public string ErrorType { get; }
    public int Status { get; }
}

/// <summary>Answers a <see cref="Refusal"/> in the form of all errors of this site.</summary>
public sealed class AnswersRefusalsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is Refusal refusal) context.Result = new ObjectResult(new { message = refusal.Message, errorType = refusal.ErrorType }) { StatusCode = refusal.Status };
    }
}

/// <summary>What all look-ups for Claude share: choices, Swiss days, pages and groups.</summary>
public static class Look
{
    private const int MaxTake = 100;
    private const int MaxGroups = 50;

    /// <summary>
    /// The choice that was meant, whatever its capitals and accents, or null when nothing was said. Anything else is
    /// refused: a filter that is silently ignored gives an answer that looks right and is wrong.
    /// </summary>
    public static string? Choice(string what, string? said, params string[] choices)
    {
        if (string.IsNullOrWhiteSpace(said)) return null;
        return choices.FirstOrDefault(choice => Plain(choice) == Plain(said))
            ?? throw new Refusal("unknown_choice", $"There is no {what} \"{Start(said.Trim(), 60)}\". There is: {string.Join(", ", choices)}.");
    }

    /// <summary>Small letters without accents, to compare what people typed.</summary>
    public static string Plain(string? text)
    {
        var plain = new StringBuilder();
        foreach (var c in (text ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(c);
        }
        return plain.ToString();
    }

    public static string Start(string text, int most) => text.Length <= most ? text : text[..most] + "…";

    /// <summary>A text for an answer: null when there is none, which the JSON leaves out.</summary>
    public static string? Text(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>What somebody on the waitlist, or the member who referred them, wrote: without the sentence that the site itself starts a message with.</summary>
    public static string? Theirs(string? message)
    {
        var text = message ?? "";
        foreach (var own in new[] { Applicant.JoinedOnTheSite, Applicant.ReferredInTheCrm }) if (text.StartsWith(own, StringComparison.Ordinal)) text = text[own.Length..];
        return Text(text);
    }

    /// <summary>What to look for, said in several ways: the same thing in other words or languages. A code of before December 2026 is meant as it is written now.</summary>
    public static List<string> Wordings(string[]? said)
    {
        var wordings = (said ?? Array.Empty<string>()).Where(w => !string.IsNullOrWhiteSpace(w)).Select(ReferralCodes.InText).ToList();
        return wordings.Count > 6 || wordings.Any(w => w.Length > 100) ? throw new Refusal("invalid_words", "At most 6 wordings of 100 letters each.") : wordings;
    }

    /// <summary>"a", "a and b", "a, b and c".</summary>
    public static string Joined(IReadOnlyList<string> parts) =>
        parts.Count < 2 ? string.Concat(parts) : $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}";

    public static string Digits(string? text) => new((text ?? "").Where(char.IsAsciiDigit).ToArray());

    // ---- days: always Swiss ones ----------------------------------------------------------------

    public static DateTimeOffset? At(string? stored) =>
        DateTimeOffset.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;

    public static DateOnly? DayOf(string? stored) => At(stored) is { } at ? MeetingCalendar.TodayInZurich(at.UtcDateTime) : null;

    /// <summary>A stored moment as answers give it: "2026-12-24T09:30:00Z".</summary>
    public static string? Moment(string? stored) => At(stored) is { } at ? Moment(at) : null;

    public static string Moment(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static string? Day(string? stored) => DayOf(stored) is { } day ? MeetingCalendar.FormatDate(day) : null;

    /// <summary>The first and the last day of a filter, both included. Either may be left out.</summary>
    public static Period Days(string? from, string? to)
    {
        static DateOnly? Parse(string what, string? said) =>
            string.IsNullOrWhiteSpace(said) ? null
            : MeetingCalendar.TryParseDate(said, out var day) ? day
            : throw new Refusal("invalid_range", $"{what} must be a day, as yyyy-MM-dd.");

        var days = new Period(Parse("from", from), Parse("to", to));
        return days.From > days.To ? throw new Refusal("invalid_range", "The first day is after the last day.") : days;
    }

    public readonly record struct Period(DateOnly? From, DateOnly? To)
    {
        public bool Has(DateOnly? day) => (From is null || day >= From) && (To is null || day <= To);
    }

    // ---- pages and groups -----------------------------------------------------------------------

    /// <summary>How many to show. Refused, not cut to size: whoever asks for 200 and gets 100 goes on with page 2 and misses 100.</summary>
    public static int Take(int? said) =>
        said is < 1 or > MaxTake ? throw new Refusal("invalid_range", $"take must be from 1 to {MaxTake}.") : said ?? 20;

    /// <summary>The page of a list that was asked for. With groups and no <c>take</c> the rows themselves are left out, and the pages are those of the groups.</summary>
    public sealed record Page(int Number, int Take, bool Shown)
    {
        public int OfGroups => Shown ? 1 : Number;

        public static Page Of(LookListRequest ask, bool grouped)
        {
            if (ask.Page is < 1 or > 100_000) throw new Refusal("invalid_range", "page must be 1 or more.");
            return new Page(ask.Page ?? 1, Look.Take(ask.Take), !grouped || ask.Take is not null);
        }

        public IEnumerable<object>? Items<T>(IReadOnlyList<T> rows, Func<T, object> show) =>
            Shown ? rows.Skip((Number - 1) * Take).Take(Take).Select(show) : null;
    }

    /// <summary>
    /// How many rows have one key. The id when the key is a person's name; the rows when something else of them is counted,
    /// such as the browsers of many page views.
    /// </summary>
    public sealed record Group(string Key, int Count, string? Id = null, int? Rows = null)
    {
        public static Group Of<T>((string Key, string? Id) key, IEnumerable<T> rows, Func<IEnumerable<T>, int>? size) =>
            size is null ? new(key.Key, rows.Count(), key.Id) : new(key.Key, size(rows), key.Id, rows.Count());
    }

    /// <summary>
    /// Fifty groups: the biggest first, or all in the order of their keys, where the first page has the last ones.
    /// More: how many come after this page.
    /// </summary>
    /// <param name="size">What counts of a group, when it is not its rows.</param>
    public static (List<Group> Shown, int? More) Groups<T>(IEnumerable<T> rows, Func<T, (string Key, string? Id)> key, bool inOrder, Func<IEnumerable<T>, int>? size = null, int page = 1)
    {
        var groups = rows.GroupBy(key).Select(g => Group.Of(g.Key, g, size)).ToList();
        var sorted = inOrder
            ? groups.OrderByDescending(g => g.Key, StringComparer.Ordinal)
            : groups.OrderByDescending(g => g.Count).ThenBy(g => g.Key, StringComparer.Ordinal).ThenBy(g => g.Id, StringComparer.Ordinal);
        var shown = sorted.Skip((page - 1) * MaxGroups).Take(MaxGroups);
        var more = groups.Count - page * MaxGroups;
        return ((inOrder ? shown.Reverse() : shown).ToList(), more > 0 ? more : null);
    }
}
