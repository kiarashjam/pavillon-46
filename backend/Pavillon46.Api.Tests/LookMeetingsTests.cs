using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>POST /api/assistant/look/meetings: requests and meetings, filtered, grouped and paged.</summary>
public class LookMeetingsTests
{
    private const string Path = "/api/assistant/look/meetings";

    private static string Day(int fromToday) => MeetingCalendar.FormatDate(MeetingCalendar.TodayInZurich(DateTime.UtcNow).AddDays(fromToday));

    private static async Task<JsonElement> AskAsync(HttpClient claude, object ask) => await (await claude.PostAsJsonAsync(Path, ask)).JsonAsync();

    private static string Ids(JsonElement list) => string.Join(" ", list.EnumerateArray().Select(i => i.GetProperty("id").GetString()));

    [Fact]
    public async Task The_list_agrees_with_the_console_and_each_filter_finds_exactly_its_meetings()
    {
        await using var site = new Site();
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        await site.MeetingAsync("past", "Old Guest", Day(-20), MeetingStatuses.Booked, b => b.HostId = marc.Id);
        await site.MeetingAsync("missed", "Late Guest", Day(-2), change: b => b.HostId = anna.Id);
        await site.MeetingAsync("next", "Gil Guest", Day(3), MeetingStatuses.Booked, b => (b.MeetingType, b.Place, b.HostId, b.CrmLeadId) = (MeetingKinds.Hotel, "Hôtel du Lac, Vevey", anna.Id, ""));
        await site.MeetingAsync("later", "Lea Guest", Day(9), change: b => (b.HostId, b.HostName) = (marc.Id, "A name from before"));
        await site.MeetingAsync("off", "Off Guest", Day(5), MeetingStatuses.Cancelled, b => (b.MeetingType, b.CrmLeadId, b.CrmSyncedStatus) = (MeetingKinds.InPerson, "", "requested"));

        var console = await (await claude.GetAsync("/api/admin/meetings/bookings")).JsonAsync();
        var all = await AskAsync(claude, new { });
        Assert.Equal("next off later missed past", Ids(all.GetProperty("items")));
        Assert.Equal(Ids(console.GetProperty("bookings")), Ids(all.GetProperty("items")));
        Assert.Equal(console.GetProperty("requested").GetInt32(), (await AskAsync(claude, new { status = "requested", from = Day(0) })).GetProperty("total").GetInt32());
        Assert.Equal(console.GetProperty("notInCrm").GetInt32(), (await AskAsync(claude, new { only = "not_in_crm" })).GetProperty("total").GetInt32());

        foreach (var (ask, expected) in new (object, string)[]
        {
            (new { status = "Confirmed" }, "next past"),
            (new { status = "cancelled" }, "off"),
            (new { from = Day(3), to = Day(5) }, "next off"),
            (new { way = "club" }, "off"),
            (new { way = "video" }, "later missed past"),
            (new { only = "never_answered" }, "missed"),
            (new { host = "me" }, "next missed"),
            (new { host = marc.Id }, "later past"),
            (new { host = "nobody" }, "off"),
            (new { words = new[] { "hotel lac" } }, "next"),
            (new { words = new[] { "lea" }, status = "confirmed" }, ""),
        })
        {
            var answer = await AskAsync(claude, ask);
            Assert.Equal((ask, expected), (ask, Ids(answer.GetProperty("items"))));
            Assert.Equal(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, answer.GetProperty("total").GetInt32());
        }

        string Groups(JsonElement answer) => string.Join(", ", answer.GetProperty("groups").EnumerateArray().Select(g => $"{g.GetProperty("key").GetString()} {g.GetProperty("count").GetInt32()}"));
        Assert.Equal("Anna Example 2, Marc Example 2, nobody 1", Groups(await AskAsync(claude, new { groupBy = "host" })));
        Assert.Equal("confirmed 2, requested 2, cancelled 1", Groups(await AskAsync(claude, new { groupBy = "status" })));

        // Only what is confirmed and still to come is something to do; where to go stays in the guest's own words.
        Assert.Equal("next", Ids(JsonSerializer.SerializeToElement(all.GetProperty("items").EnumerateArray().Where(i => i.TryGetProperty("toDo", out var todo) && todo.GetString() == "Go to the place they gave"))));
        Assert.Single(all.GetProperty("items").EnumerateArray(), i => i.TryGetProperty("toDo", out var _));
    }

    [Fact]
    public async Task Pages_show_every_meeting_once_also_when_they_are_at_the_same_time()
    {
        await using var site = new Site();
        var claude = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        for (var i = 0; i < 23; i++) await site.MeetingAsync($"id{i}", "Same Time", Day(i % 2 == 0 ? 7 : -7));

        var seen = new List<string>();
        for (var page = 1; page <= 4; page++)
            seen.AddRange((await AskAsync(claude, new { take = 7, page })).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!));
        Assert.Equal((23, 23), (seen.Count, seen.Distinct().Count()));
    }

    [Fact]
    public async Task What_the_list_does_not_know_is_refused()
    {
        await using var site = new Site();
        var claude = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        foreach (var ask in new object[] { new { status = "booked" }, new { way = "walk" }, new { host = "Marc" }, new { only = "late" }, new { groupBy = "week" } })
            await claude.PostAsJsonAsync(Path, ask).RefusedAsync(400, "unknown_choice");
    }
}
