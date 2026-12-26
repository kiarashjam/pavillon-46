using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>What Claude finds here by what somebody says. How well words fit is tested in SearchTests, with the examples of all our systems.</summary>
public class LookSearchTests
{
    private static async Task<(Site Site, HttpClient Claude, Admin Anna)> OpenAsync()
    {
        var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        var mia = await site.MemberAsync("mia", "Mia Jaquet", change: m => (m.Phone, m.City) = ("+41 79 555 01 23", "Genève"));
        await site.ApplicantAsync("ada", "Ada Rochat", by: mia, change: a => (a.Message, a.ApplicationCode) = ("We would like to celebrate our wedding by the lake.", "APP-7KQ2XN"));
        await site.ApplicantAsync("mia", "Mia Jaquet");
        await site.MeetingAsync("tom", "Tom Weber", Invented.Day(9), change: b => (b.HostId, b.MeetingType, b.Place) = (anna.Id, MeetingKinds.Hotel, "Hôtel du Lac"));
        await site.Get<INewsletterStore>().UpsertAsync(new Newsletter { Id = "winter", TitleEn = "Snow in the garden", TitleFr = "Neige au jardin", BodyFr = "Le sauna ouvre en janvier.", Tag = "winter", CreatedAt = Invented.On("2026-03-01"), SourceBrief = "SECRET" });
        return (site, claude, anna);
    }

    private static async Task<JsonElement> AskAsync(HttpClient claude, object ask) => await (await claude.PostAsJsonAsync("/api/assistant/look/search", ask)).JsonAsync();

    private static string Found(JsonElement answer) =>
        string.Join(", ", answer.GetProperty("found").EnumerateArray().Select(hit => $"{hit.GetProperty("kind").GetString()} {hit.GetProperty("id").GetString()} {hit.GetProperty("fit").GetString()}"));

    [Fact]
    public async Task Each_kind_is_found_by_what_people_say_and_can_be_opened()
    {
        var (site, claude, anna) = await OpenAsync();
        await using var open = site;
        foreach (var (said, expected) in new[]
        {
            // Ada was referred by her: that fits too, but less.
            ("Jacket", "member mia close, applicant mia close, applicant ada close"),
            ("Mia Jaquet", "member mia exact, applicant mia exact, applicant ada exact"),
            ("079 555 01 23", "member mia exact"),
            ("P46-MIA", "member mia exact"),
            ("who has pav-mia", "member mia exact"),
            ("Geneva", "member mia exact"),
            ("app-7kq2xn", "applicant ada exact"),
            ("lake wedding", "applicant ada exact"),
            ("Hotel Lac", "meeting tom exact"),
            ("sauna", "newsletter winter exact"),
            ("neige", "newsletter winter exact"),
        })
        {
            var answer = await AskAsync(claude, new { words = new[] { said } });
            Assert.Equal((said, expected), (said, Found(answer)));
            foreach (var hit in answer.GetProperty("found").EnumerateArray())
            {
                var record = await (await claude.GetAsync($"/api/assistant/look/record/{hit.GetProperty("kind").GetString()}/{hit.GetProperty("id").GetString()}")).JsonAsync();
                Assert.Equal(record.GetProperty("title").GetString(), hit.GetProperty("title").GetString());
            }
        }
        // A colleague by name, for "give it to Anna": never by their address, and not when they have left.
        await site.Get<IAdminStore>().UpsertAsync(new Admin { Id = "left", FirstName = "Anna", LastName = "Gone", Email = "gone@example.com", Status = "inactive" });
        await site.Get<IAdminStore>().UpsertAsync(new Admin { Id = "zoe", FirstName = "Zoe", LastName = "Martin", Email = "frontdesk@example.com" });
        foreach (var (said, expected) in new[] { ("Anna", $"colleague {anna.Id} exact"), ("Zoë", "colleague zoe exact"), ("Gone", ""), ("frontdesk", "") })
            Assert.Equal((said, expected), (said, Found(await AskAsync(claude, new { words = new[] { said }, kinds = new[] { "colleague" } }))));
    }

    [Fact]
    public async Task An_entry_without_a_day_is_found_and_does_not_stop_the_search_in_the_others()
    {
        var (site, claude, _) = await OpenAsync();
        await using var open = site;
        await site.MeetingAsync("old", "Tom Weber", "", change: b => b.CreatedAt = "");

        Assert.Equal("meeting tom exact, meeting old exact", Found(await AskAsync(claude, new { words = new[] { "Tom Weber" } })));
    }

    [Fact]
    public async Task The_answer_says_where_it_looked_why_it_fits_and_what_nobody_wrote()
    {
        var (site, claude, _) = await OpenAsync();
        await using var open = site;

        var wedding = await AskAsync(claude, new { words = new[] { "mariage", "wedding" }, kinds = new[] { "Applicant", "lead" } });
        Assert.Equal("[\"applicant\"]", wedding.GetProperty("looked").GetRawText());
        Assert.Contains("celebrate our wedding", wedding.GetProperty("found")[0].GetProperty("quote").GetString());
        Assert.Equal("jaquet", (await AskAsync(claude, new { words = new[] { "Jacket" } })).GetProperty("found")[0].GetProperty("matched").GetString());

        // Notes, contracts and keys say SECRET.
        var nothing = await AskAsync(claude, new { words = new[] { "secret" } });
        Assert.Equal(("", 0), (Found(nothing), nothing.GetProperty("words").GetProperty("secret").GetInt32()));
        Assert.Equal("[\"colleague\",\"member\",\"applicant\",\"meeting\",\"newsletter\"]", nothing.GetProperty("looked").GetRawText());

        await claude.PostAsJsonAsync("/api/assistant/look/search", new { words = new[] { "mia" }, kinds = new[] { "guest" } }).RefusedAsync(400, "unknown_choice");
        foreach (var ask in new object[] { new { }, new { words = new[] { " " } }, new { words = Enumerable.Repeat("a", 7) }, new { words = new[] { new string('a', 101) } } })
            await claude.PostAsJsonAsync("/api/assistant/look/search", ask).RefusedAsync(400, "invalid_words");
        await claude.PostAsJsonAsync("/api/assistant/look/search", new { words = new[] { "mia" }, take = 101 }).RefusedAsync(400, "invalid_range");
        Assert.Equal(HttpStatusCode.BadRequest, (await claude.PostAsJsonAsync("/api/assistant/look/search", new { word = "mia" })).StatusCode);
    }

    [Fact]
    public async Task A_list_means_the_same_by_a_word_as_the_search()
    {
        var (site, claude, _) = await OpenAsync();
        await using var open = site;
        foreach (var said in new[] { "Jacket", "wedding", "Weber", "Geneva", "Xaver", "P46-MIA", "PAV-MIA" })
        {
            // What fits only a little is shown when nothing better is there, and is on no list.
            var answer = await AskAsync(claude, new { words = new[] { said } });
            var counts = Found(answer).Contains("weak") ? JsonSerializer.SerializeToElement(new { }) : answer.GetProperty("counts");
            foreach (var (kind, list, ask) in new (string, string, object)[]
            {
                ("member", "people", new { group = "members", words = new[] { said } }),
                ("applicant", "people", new { group = "waitlist", words = new[] { said } }),
                ("meeting", "meetings", new { words = new[] { said } }),
            })
            {
                var total = (await (await claude.PostAsJsonAsync($"/api/assistant/look/{list}", ask)).JsonAsync()).GetProperty("total").GetInt32();
                var found = counts.TryGetProperty(kind, out var n) ? n.GetInt32() : 0;
                Assert.Equal((said, kind, found), (said, kind, total));
            }
        }
    }
}
