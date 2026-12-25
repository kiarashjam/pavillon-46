using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>POST /api/assistant/look/people: members and the waitlist, filtered, grouped and paged.</summary>
public class LookPeopleTests
{
    private const string Path = "/api/assistant/look/people";

    private static async Task<(Site Site, HttpClient Claude)> OpenAsync()
    {
        var site = new Site();
        return (site, await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna"))));
    }

    private static async Task<JsonElement> AskAsync(HttpClient claude, object ask) => await (await claude.PostAsJsonAsync(Path, ask)).JsonAsync();

    private static async Task<string> FoundAsync(HttpClient claude, object ask)
    {
        var answer = await AskAsync(claude, ask);
        var ids = answer.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToList();
        Assert.Equal(answer.GetProperty("total").GetInt32(), ids.Count);
        return string.Join(" ", ids);
    }

    private static string Groups(JsonElement answer) =>
        string.Join(", ", answer.GetProperty("groups").EnumerateArray().Select(g => $"{g.GetProperty("key").GetString()} {g.GetProperty("count").GetInt32()}"));

    private static async Task FillAsync(Site site)
    {
        var nora = await site.MemberAsync("nora", "Nora Perrin", "2026-01-05", m => (m.LastLoginAt, m.City, m.MembershipStartDate) = (Invented.On("2026-03-01"), "Lutry", "2026-02-01"));
        await site.MemberAsync("hugo", "Hugo Müller", "2026-01-06", m => (m.NewsletterOptOut, m.Status, m.PreferredLanguage) = (true, "suspended", "en"));
        await site.ApplicantAsync("emma", "Emma Girard", "2026-02-01", nora, a => (a.City, a.Phone) = ("Genève", "+41 79 000 00 61"));
        await site.ApplicantAsync("emma2", "Emma Girard", "2026-03-02", change: a => (a.Email, a.Status) = ("EMMA@example.com", "declined"));
        await site.ApplicantAsync("paul", "Paul Meier", "2026-03-03", nora, a => (a.Status, a.PreferredLanguage) = ("reviewing", "en"));
        // The second waitlist entry of a member. In Lutry it was already the first of April.
        await site.ApplicantAsync("hugo2", "Hugo Müller", change: a => (a.Email, a.CreatedAt, a.Status) = ("hugo@example.com", "2026-03-31T22:30:00Z", "accepted"));
    }

    [Fact]
    public async Task Each_filter_finds_exactly_the_rows_it_names()
    {
        var (site, claude) = await OpenAsync();
        await using var open = site;
        await FillAsync(site);
        foreach (var (ask, expected) in new (object, string)[]
        {
            (new { }, "hugo2 paul emma2 emma hugo nora"),
            (new { group = "members" }, "hugo nora"),
            (new { group = "Waitlist", sort = "oldest" }, "emma emma2 paul hugo2"),
            (new { sort = "name" }, "emma emma2 paul hugo hugo2 nora"),
            (new { status = "Suspended" }, "hugo"),
            (new { status = "waiting" }, "paul emma"),
            (new { from = "2026-03-03", to = "2026-03-31" }, "paul"),
            (new { from = "2026-04-01" }, "hugo2"),
            (new { only = "referred" }, "paul emma"),
            (new { group = "waitlist", only = "not_referred" }, "hugo2 emma2"),
            (new { only = "several_entries" }, "emma2 emma"),
            (new { only = "newsletter_off" }, "hugo"),
            (new { only = "never_signed_in" }, "hugo"),
            (new { only = "start_unknown" }, "hugo"),
            (new { words = new[] { "mull" } }, "hugo2 hugo"),
            (new { words = new[] { "geneve", "meier paul" } }, "paul emma"),
            (new { words = new[] { "079 000 00 61" } }, "emma"),
            (new { words = new[] { "emma meier" } }, ""),
        })
        {
            Assert.Equal((ask, expected), (ask, await FoundAsync(claude, ask)));
        }
    }

    [Fact]
    public async Task Rows_and_different_people_are_counted_apart_and_groups_add_up()
    {
        var (site, claude) = await OpenAsync();
        await using var open = site;
        await FillAsync(site);
        // Married since: still one referrer, under the name of today.
        await site.MemberAsync("nora", "Nora Weber", "2026-01-05");

        var all = await AskAsync(claude, new { groupBy = "referrer" });
        Assert.Equal((6, 4), (all.GetProperty("total").GetInt32(), all.GetProperty("differentPeople").GetInt32()));
        Assert.Equal("not referred 4, Nora Weber 2", Groups(all));
        Assert.False(all.TryGetProperty("items", out _));
        Assert.Equal("2026-01 2, 2026-02 1, 2026-03 2, 2026-04 1", Groups(await AskAsync(claude, new { groupBy = "month" })));
        Assert.Equal("reviewing 1", Groups(await AskAsync(claude, new { groupBy = "status", words = new[] { "paul" } })));
        Assert.Equal("fr 4, en 2", Groups(await AskAsync(claude, new { groupBy = "language" })));

        var console = await (await (await site.SignInAsync(await site.AddAdminAsync("Marc"))).GetAsync("/api/admin/applicants")).JsonAsync();
        Assert.Equal(console.GetProperty("total").GetInt32(), (await AskAsync(claude, new { group = "waitlist" })).GetProperty("total").GetInt32());
        Assert.Equal(console.GetProperty("pending").GetInt32(), (await AskAsync(claude, new { group = "waitlist", status = "waiting" })).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Who_looks_for_a_town_hears_how_many_never_gave_one()
    {
        var (site, claude) = await OpenAsync();
        await using var open = site;
        await FillAsync(site);
        async Task<string> Unknown(object ask) =>
            (await AskAsync(claude, ask)).TryGetProperty("townUnknown", out var town) ? $"{town.GetProperty("count").GetInt32()} of {town.GetProperty("of").GetInt32()}" : "-";

        // Emma is from Geneva and Nora from Lutry. Emma's second entry, Paul and both of Hugo's say nothing.
        Assert.Equal("4 of 6", await Unknown(new { words = new[] { "Geneve" } }));
        Assert.Equal("3 of 4", await Unknown(new { group = "waitlist", words = new[] { "Genève" }, groupBy = "status" }));
        Assert.Equal("1 of 2", await Unknown(new { group = "waitlist", status = "waiting", words = new[] { "Genève" } }));
        // Not a town, or one that nobody of these gave.
        foreach (var ask in new object[] { new { }, new { words = new[] { "Hugo" } }, new { words = new[] { "Emma Genève" } }, new { group = "members", words = new[] { "Genève" } } })
            Assert.Equal((ask, "-"), (ask, await Unknown(ask)));
    }

    [Fact]
    public async Task Pages_show_every_row_once_also_when_many_came_at_the_same_moment()
    {
        var (site, claude) = await OpenAsync();
        await using var open = site;
        for (var i = 0; i < 47; i++) await site.ApplicantAsync($"id{i}", "Same Name");

        foreach (var sort in new[] { "newest", "oldest", "name" })
        {
            var seen = new List<string>();
            for (var page = 1; page <= 6; page++)
            {
                var answer = await AskAsync(claude, new { sort, take = 10, page });
                Assert.Equal(47, answer.GetProperty("total").GetInt32());
                seen.AddRange(answer.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!));
            }
            Assert.Equal(47, seen.Count);
            Assert.Equal(47, seen.Distinct().Count());
        }
    }

    [Fact]
    public async Task Groups_have_pages_of_fifty_and_say_how_many_come_after()
    {
        var (site, claude) = await OpenAsync();
        await using var open = site;
        for (var i = 10; i < 70; i++) await site.ApplicantAsync($"id{i}", "Emma Girard", $"{1960 + i}-05-05", await site.MemberAsync($"m{i}", $"Nora P{i}", "2026-01-05"));
        await site.ApplicantAsync("twice", "Paul Meier", "2029-05-05", await site.MemberAsync("m69", "Nora P69", "2026-01-05"));

        async Task<(string First, string Last, int Shown, int? More)> Page(object ask)
        {
            var answer = await AskAsync(claude, ask);
            var keys = answer.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("key").GetString()!).ToList();
            return (keys.First(), keys.Last(), keys.Count, answer.TryGetProperty("moreGroups", out var more) ? more.GetInt32() : null);
        }
        // The biggest first, and then by name.
        Assert.Equal(("Nora P69", "Nora P58", 50, 10), await Page(new { group = "waitlist", groupBy = "referrer" }));
        Assert.Equal(("Nora P59", "Nora P68", 10, null), await Page(new { group = "waitlist", groupBy = "referrer", page = 2 }));
        // The last months first, each page in the order of the calendar.
        Assert.Equal(("1980-05", "2029-05", 50, 10), await Page(new { group = "waitlist", groupBy = "month" }));
        Assert.Equal(("1970-05", "1979-05", 10, null), await Page(new { group = "waitlist", groupBy = "month", page = 2 }));
        // With a list beside them, the pages are those of the list.
        Assert.Equal(("1980-05", "2029-05", 50, 10), await Page(new { group = "waitlist", groupBy = "month", take = 5, page = 2 }));
    }

    [Fact]
    public async Task Waiting_is_counted_in_days_and_only_for_those_without_an_answer()
    {
        var (site, claude) = await OpenAsync();
        await using var open = site;
        string Ago(int days) => DateTime.UtcNow.AddDays(-days).ToString("o");
        await site.ApplicantAsync("long", "Long Waiting", change: a => a.CreatedAt = Ago(40));
        await site.ApplicantAsync("short", "Short Waiting", change: a => a.CreatedAt = Ago(30));
        await site.ApplicantAsync("done", "Has Answer", change: a => (a.CreatedAt, a.Status) = (Ago(90), "accepted"));

        Assert.Equal("long", await FoundAsync(claude, new { waitingLongerThanDays = 30 }));
        Assert.Equal("short long", await FoundAsync(claude, new { waitingLongerThanDays = 29 }));
        var item = (await AskAsync(claude, new { words = new[] { "long" } })).GetProperty("items")[0];
        Assert.Equal(40, item.GetProperty("waitingDays").GetInt32());
    }

    [Fact]
    public async Task What_the_list_does_not_know_is_refused_and_never_ignored()
    {
        var (site, claude) = await OpenAsync();
        await using var open = site;
        foreach (var ask in new object[]
        {
            new { status = "hot" }, new { group = "members", status = "pending" }, new { group = "waitlist", only = "newsletter_off" }, new { group = "members", waitingLongerThanDays = 3 },
            new { only = "vip" }, new { groupBy = "city" }, new { sort = "best" }, new { group = "guests" },
        })
            await claude.PostAsJsonAsync(Path, ask).RefusedAsync(400, "unknown_choice");
        foreach (var ask in new object[] { new { take = 101 }, new { take = 0 }, new { page = 0 }, new { from = "1.2.2026" }, new { from = "2026-02-02", to = "2026-02-01" }, new { waitingLongerThanDays = -1 } })
            await claude.PostAsJsonAsync(Path, ask).RefusedAsync(400, "invalid_range");
        await claude.PostAsJsonAsync(Path, new { words = Enumerable.Repeat("a", 7) }).RefusedAsync(400, "invalid_words");
        Assert.Equal(400, (int)(await claude.PostAsJsonAsync(Path, new { statuses = new[] { "pending" } })).StatusCode);
    }
}
