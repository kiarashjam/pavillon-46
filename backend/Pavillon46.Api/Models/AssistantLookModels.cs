using System.Text.Json.Serialization;

namespace Pavillon46.Api.Models;

// What Claude's side sends to the look-ups (AssistantLookController). Everything may be left out. A field that nobody
// knows is refused, not ignored: an answer without the filter that was asked for looks right and is wrong.

public abstract class LookListRequest
{
    // The same thing said in up to 6 ways: whoever surely fits one of them. As forgiving as the search (LookSearch).
    public string[]? Words { get; set; }
    // The first and the last day, both included, as yyyy-MM-dd in Swiss time.
    public string? From { get; set; }
    public string? To { get; set; }
    // 1 to 100, 20 when left out; and the page, from 1.
    public int? Take { get; set; }
    public int? Page { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LookPeopleRequest : LookListRequest
{
    public string? Group { get; set; }
    public string? Status { get; set; }
    public int? WaitingLongerThanDays { get; set; }
    public string? Only { get; set; }
    public string? GroupBy { get; set; }
    public string? Sort { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LookMeetingsRequest : LookListRequest
{
    public string? Status { get; set; }
    public string? Way { get; set; }
    // An administrator's id, "me" or "nobody".
    public string? Host { get; set; }
    public string? Only { get; set; }
    public string? GroupBy { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LookSearchRequest
{
    // The one field that is needed: the same thing said in up to 6 ways.
    public string[]? Words { get; set; }
    // Only these kinds of record. All that this site has when left out.
    public string[]? Kinds { get; set; }
    // 1 to 100, 10 when left out.
    public int? Take { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LookNumbersRequest
{
    // The one field that is needed.
    public string? What { get; set; }
    // As yyyy-MM-dd, both included. The last thirty days when both are left out.
    public string? From { get; set; }
    public string? To { get; set; }
    public string? By { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LookNewsRequest
{
    // The one field that is needed: a Swiss day, or a moment with its zone. At most 31 days ago.
    public string? Since { get; set; }
    // The same, and not included any more: the day after the last one. Up to now when left out.
    public string? Until { get; set; }
    public int? Take { get; set; }
}
