using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>POST /api/assistant/look/meetings: requests and meetings, filtered, grouped and paged.</summary>
public class LookMeetingsTests
{
    private const string Path = "/api/assistant/look/meetings";

    private static async Task<JsonElement> AskAsync(HttpClient claude, object ask) => await (await claude.PostAsJsonAsync(Path, ask)).JsonAsync();

    private static string Ids(JsonElement list) => string.Join(" ", list.EnumerateArray().Select(i => i.GetProperty("id").GetString()));

    [Fact]
    public async Task The_list_agrees_with_the_console_and_each_filter_finds_exactly_its_meetings()
    {
        await using var site = new Site();
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        await site.MeetingAsync("past", "Old Guest", Invented.Day(-20), MeetingStatuses.Booked, b => b.HostId = marc.Id);
        await site.MeetingAsync("missed", "Late Guest", Invented.Day(-2), change: b => b.HostId = anna.Id);
        await site.MeetingAsync("next", "Gil Guest", Invented.Day(3), MeetingStatuses.Booked, b => (b.MeetingType, b.Place, b.HostId, b.CrmLeadId) = (MeetingKinds.Hotel, "Hôtel du Lac, Vevey", anna.Id, ""));
        await site.MeetingAsync("later", "Lea Guest", Invented.Day(9), change: b => (b.HostId, b.HostName) = (marc.Id, "A name from before"));
        await site.MeetingAsync("off", "Off Guest", Invented.Day(5), MeetingStatuses.Cancelled, b => (b.MeetingType, b.CrmLeadId, b.CrmSyncedStatus) = (MeetingKinds.InPerson, "", "requested"));

        var console = await (await (await site.SignInAsync(marc)).GetAsync("/api/admin/meetings/bookings")).JsonAsync();
        var all = await AskAsync(claude, new { });
        Assert.Equal("next off later missed past", Ids(all.GetProperty("items")));
        Assert.Equal(Ids(console.GetProperty("bookings")), Ids(all.GetProperty("items")));
        Assert.Equal(console.GetProperty("requested").GetInt32(), (await AskAsync(claude, new { status = "requested", from = Invented.Day(0) })).GetProperty("total").GetInt32());
        Assert.Equal(console.GetProperty("notInCrm").GetInt32(), (await AskAsync(claude, new { only = "not_in_crm" })).GetProperty("total").GetInt32());

        foreach (var (ask, expected) in new (object, string)[]
        {
            (new { status = "Confirmed" }, "next past"),
            (new { status = "cancelled" }, "off"),
            (new { status = "planned" }, "next later missed past"),
            (new { from = Invented.Day(3), to = Invented.Day(5) }, "next off"),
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

        // What was called off is left out of what is planned, and said to be there.
        async Task<string> CalledOff(object ask) => (await AskAsync(claude, ask)).TryGetProperty("calledOff", out var off) ? off.GetRawText() : "-";
        Assert.Equal(("1", "1", "0", "-"), (await CalledOff(new { status = "planned" }), await CalledOff(new { status = "planned", words = new[] { "off guest" } }),
            await CalledOff(new { status = "planned", way = "video" }), await CalledOff(new { })));

        string Groups(JsonElement answer) => string.Join(", ", answer.GetProperty("groups").EnumerateArray().Select(g => $"{g.GetProperty("key").GetString()} {g.GetProperty("count").GetInt32()}"));
        Assert.Equal("Anna Example 2, Marc Example 2, nobody 1", Groups(await AskAsync(claude, new { groupBy = "host" })));
        Assert.Equal("confirmed 2, requested 2, cancelled 1", Groups(await AskAsync(claude, new { groupBy = "status" })));

        // Only what is confirmed and still to come is something to do; where to go stays in the guest's own words.
        Assert.Equal("next", Ids(JsonSerializer.SerializeToElement(all.GetProperty("items").EnumerateArray().Where(i => i.TryGetProperty("toDo", out var todo) && todo.GetString() == "Go to the place they gave"))));
        Assert.Single(all.GetProperty("items").EnumerateArray(), i => i.TryGetProperty("toDo", out var _));
    }

    [Fact]
    public async Task Each_meeting_to_come_says_who_else_could_take_it_and_what_speaks_against_its_host()
    {
        await using var site = new Site();
        var (anna, marc, lena, left) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"), await site.AddAdminAsync("Lena"), await site.AddAdminAsync("Left"));
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        var always = Enumerable.Range(1, 7).Select(d => new MeetingWeekday { Day = d, Open = true, From = "09:00", To = "17:00" }).ToList();
        async Task Hosts(Admin admin, params string[] ways) => await site.Get<IMeetingStore>().SaveHostAsync(new MeetingHost
        {
            Id = admin.Id, Weekdays = always, MeetingTypes = ways.ToList(), Active = admin != left, Days = { new MeetingHostDay { Date = Invented.Day(admin == anna ? 7 : 50) } },
        });
        await Hosts(anna, MeetingKinds.Video, MeetingKinds.Address);
        await Hosts(marc, MeetingKinds.Video, MeetingKinds.Address);
        await Hosts(lena, MeetingKinds.Video);
        await Hosts(left, MeetingKinds.Video);
        async Task Meets(string id, int day, Admin? host, string way = MeetingKinds.Video, string status = MeetingStatuses.Requested) =>
            await site.MeetingAsync(id, "Gil Guest", Invented.Day(day), status, b => (b.MeetingType, b.HostId) = (way, host?.Id ?? ""));
        await Meets("video", 5, anna);
        await Meets("address", 6, anna, MeetingKinds.Address, MeetingStatuses.Booked);
        await Meets("away", 7, anna, MeetingKinds.Address);
        await Meets("theirs", 8, left);
        await Meets("open", 9, null);
        await Meets("alone", 10, marc, MeetingKinds.Hotel);
        await Meets("declined", 11, anna, status: MeetingStatuses.Declined);
        await Meets("past", -3, anna);

        var items = (await AskAsync(claude, new { })).GetProperty("items").EnumerateArray();
        Assert.Equal(new[]
        {
            "video - [Lena Example, Marc Example]",
            "address - [Marc Example]",
            "away is away that day [Marc Example]",
            "theirs does not take meetings any more [Anna Example, Lena Example, Marc Example]",
            "open - [Anna Example, Lena Example, Marc Example]",
            // They have it, although they do not meet at hotels. Nobody else does.
            "alone does not meet this way []",
            "declined - -",
            "past - -",
        }, items.Select(i => $"{i.GetProperty("id").GetString()} {(i.TryGetProperty("hostAgainst", out var against) ? against.GetString() : "-")} {(i.TryGetProperty("couldTake", out var others) ? $"[{string.Join(", ", others.EnumerateArray().Select(o => o.GetString()).Order())}]" : "-")}"));
        // And why the others could not, so that "nobody" is not the end of it.
        Assert.Equal(new[]
        {
            "address: Lena Example does not meet this way", "away: Lena Example does not meet this way", "alone: Anna Example does not meet this way, Lena Example does not meet this way",
        }, items.Where(i => i.TryGetProperty("whyNot", out _)).Select(i => $"{i.GetProperty("id").GetString()}: {string.Join(", ", i.GetProperty("whyNot").EnumerateArray().Select(no => $"{no.GetProperty("name").GetString()} {no.GetProperty("against").GetString()}").Order())}"));

        // And the calendar says which ways each of them meets.
        var day = (await (await claude.GetAsync($"/api/admin/meetings/days?from={Invented.Day(5)}&to={Invented.Day(5)}")).JsonAsync()).GetProperty("days")[0];
        Assert.Equal("Anna Example video address, Lena Example video, Marc Example video address",
            string.Join(", ", day.GetProperty("hosts").EnumerateArray().Select(h => $"{h.GetProperty("name").GetString()} {string.Join(" ", h.GetProperty("meetingTypes").EnumerateArray().Select(w => w.GetString()))}")));
    }

    [Fact]
    public async Task Pages_show_every_meeting_once_also_when_they_are_at_the_same_time()
    {
        await using var site = new Site();
        var claude = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        for (var i = 0; i < 23; i++) await site.MeetingAsync($"id{i}", "Same Time", Invented.Day(i % 2 == 0 ? 7 : -7));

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
