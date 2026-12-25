using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>POST /api/assistant/look/news: what somebody missed.</summary>
public class LookNewsTests
{
    private const string Path = "/api/assistant/look/news";

    private static string Ago(double hours) => DateTime.UtcNow.AddHours(-hours).ToString("o");

    private static async Task<JsonElement> AskAsync(HttpClient claude, object ask) => await (await claude.PostAsJsonAsync(Path, ask)).JsonAsync();

    private static string Items(JsonElement news) =>
        string.Join(", ", news.GetProperty("items").EnumerateArray().Select(i => $"{i.GetProperty("what").GetString()} {i.GetProperty("id").GetString()}"));

    [Fact]
    public async Task What_matters_most_comes_first_and_each_record_once()
    {
        await using var site = new Site();
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        var soon = DateTime.UtcNow.AddDays(9).ToString("yyyy-MM-dd");
        var nora = await site.MemberAsync("nora", "Nora Perrin", change: m => (m.CreatedAt, m.LastLoginAt) = (Ago(3), Ago(1)));
        await site.ApplicantAsync("ari", "Ari Applicant", change: a => a.CreatedAt = Ago(2));
        await site.ApplicantAsync("bea", "Bea Brought", by: nora, change: a => (a.CreatedAt, a.Message) = (Ago(4), Applicant.ReferredInTheCrm + " She loves sailing."));
        await site.ApplicantAsync("old", "Old Applicant", change: a => a.CreatedAt = Ago(60));
        await site.ApplicantAsync("yes", "Yes Applicant", change: a => (a.CreatedAt, a.Status, a.StatusChangedAt, a.StatusChangedBy) = (Ago(70), "accepted", Ago(9), marc.Id));
        await site.MeetingAsync("his", "Oli Open", soon, change: b => (b.CreatedAt, b.HostId) = (Ago(1), marc.Id));
        await site.MeetingAsync("hers", "Uma Urgent", soon, change: b => (b.CreatedAt, b.HostId, b.Message) = (Ago(20), anna.Id, new string('x', 400)));
        await site.MeetingAsync("nobodys", "Noe Nobody", soon, change: b => b.CreatedAt = Ago(25));
        await site.MeetingAsync("missed", "Mimi Missed", Invented.Day(-1), change: b => b.CreatedAt = Ago(40));
        await site.MeetingAsync("answered", "Asa Answered", soon, MeetingStatuses.Booked, b => (b.CreatedAt, b.DecidedAt, b.DecidedBy) = (Ago(30), Ago(5), marc.Id));
        await site.MeetingAsync("gone", "Gil Gone", soon, MeetingStatuses.Cancelled, b => (b.CreatedAt, b.DecidedAt, b.CancelledAt, b.CancelledBy, b.HostId) = (Ago(60), Ago(59), Ago(6), marc.Id, anna.Id));
        await site.MeetingAsync("mine", "Mia Mine", soon, MeetingStatuses.Declined, b => (b.CreatedAt, b.DecidedAt, b.DecidedBy) = (Ago(8), Ago(7), anna.Id));

        // Who waits for Anna or for anybody and who waits for Marc, what Marc decided about her meeting and about others, the new people, and what is too late.
        const string order = "meeting_request hers, meeting_request nobodys, meeting_request his, meeting_cancelled gone, meeting_confirmed answered, waitlist_accepted yes, waitlist ari, new_member nora, referral bea, meeting_request missed";
        var news = await AskAsync(claude, new { since = Ago(48) });
        Assert.Equal(order, Items(news));
        var (first, bea) = (news.GetProperty("items")[0], news.GetProperty("items")[8]);
        Assert.Equal($"Asked for a meeting on {soon} 10:00, not answered yet, with Anna Example", first.GetProperty("detail").GetString());
        Assert.Equal((new string('x', 300) + "…", true), (first.GetProperty("text").GetString(), first.GetProperty("fromOutside").GetBoolean()));
        Assert.Equal(("She loves sailing.", "Nora Perrin"), (bea.GetProperty("text").GetString(), bea.GetProperty("who").GetString()));
        Assert.Equal("Marc Example", news.GetProperty("items")[3].GetProperty("who").GetString());
        // What Anna did herself is counted, and is no news to her. Nora's sign-in is nobody's news.
        Assert.Equal("""{"meeting_request":6,"meeting_cancelled":1,"meeting_declined":1,"meeting_confirmed":1,"waitlist_accepted":1,"new_member":1,"referral":1,"waitlist":1}""", news.GetProperty("counts").GetRawText());
        Assert.Equal("""{"meeting_declined":1}""", news.GetProperty("mine").GetRawText());

        var two = await AskAsync(claude, new { since = Ago(48), take = 2 });
        Assert.Equal(("meeting_request hers, meeting_request nobodys", 8), (Items(two), two.GetProperty("moreItems").GetInt32()));

        // Another colleague's answer is news to Anna; to Marc his own is not, and it is he who did it.
        var marcs = await AskAsync(await site.SessionAsync(await site.KeyAsync(marc)), new { since = Ago(48) });
        Assert.StartsWith("meeting_request his, meeting_request nobodys, meeting_request hers, meeting_declined mine", Items(marcs));
        Assert.DoesNotContain("answered", Items(marcs));
        Assert.Equal("""{"meeting_cancelled":1,"meeting_confirmed":1,"waitlist_accepted":1}""", marcs.GetProperty("mine").GetRawText());
    }

    [Fact]
    public async Task Everything_is_between_the_two_moments_and_the_last_one_is_out()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        // The start of two days in Lutry, not in London.
        var (monday, tuesday) = (MeetingCalendar.ResolveInstant(DateOnly.Parse(Invented.Day(-6)), TimeOnly.MinValue), MeetingCalendar.ResolveInstant(DateOnly.Parse(Invented.Day(-5)), TimeOnly.MinValue));
        async Task Joins(string id, DateTimeOffset at) => await site.ApplicantAsync(id, "Ari Applicant", change: a => a.CreatedAt = at.UtcDateTime.ToString("o"));
        await Joins("before", monday.AddSeconds(-1));
        await Joins("first", monday);
        await Joins("last", tuesday.AddSeconds(-1));
        await Joins("after", tuesday);
        // Declined by Anna on the day itself, and one that she declined later: in this time it was only asked for.
        await site.MeetingAsync("own", "Gil Guest", Invented.Day(9), MeetingStatuses.Declined, b => (b.CreatedAt, b.DecidedAt, b.DecidedBy) = (monday.AddHours(1).UtcDateTime.ToString("o"), monday.AddHours(2).UtcDateTime.ToString("o"), anna.Id));
        await site.MeetingAsync("later", "Lea Guest", Invented.Day(9), MeetingStatuses.Declined, b => (b.CreatedAt, b.DecidedAt, b.DecidedBy) = (monday.AddHours(3).UtcDateTime.ToString("o"), tuesday.AddHours(2).UtcDateTime.ToString("o"), anna.Id));

        foreach (var ask in new object[] { new { since = Invented.Day(-6), until = Invented.Day(-5) }, new { since = monday, until = tuesday } })
        {
            var news = await AskAsync(claude, ask);
            Assert.Equal("waitlist last, waitlist first, meeting_request later", Items(news));
            Assert.Equal("""{"meeting_request":2,"meeting_declined":1,"waitlist":2} {"meeting_declined":1}""", $"{news.GetProperty("counts").GetRawText()} {news.GetProperty("mine").GetRawText()}");
        }
        // Nothing of one's own is not said at all.
        Assert.False((await AskAsync(claude, new { since = tuesday, until = tuesday.AddHours(1) })).TryGetProperty("mine", out _));
        // Up to the end of today is not over yet.
        Assert.Equal("waitlist after", Items(await AskAsync(claude, new { since = Invented.Day(-5), until = Invented.Day(1) })).Split(", ")[^1]);
        foreach (var ask in new object[] { new { since = Invented.Day(-5), until = Invented.Day(-5) }, new { since = Invented.Day(-5), until = Invented.Day(-6) }, new { since = Invented.Day(-5), until = "tomorrow" } })
            await claude.PostAsJsonAsync(Path, ask).RefusedAsync(400, "invalid_range");
    }

    [Fact]
    public async Task Requests_that_nobody_answered_in_time_do_not_hide_the_rest()
    {
        await using var site = new Site();
        var claude = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        for (var i = 0; i < 12; i++) await site.MeetingAsync($"late{i}", "Lou Late", Invented.Day(-1), change: b => b.CreatedAt = Ago(50 + i));
        await site.ApplicantAsync("ari", "Ari Applicant", change: a => a.CreatedAt = Ago(70));

        var news = await AskAsync(claude, new { since = Ago(80), take = 40 });
        Assert.Equal("waitlist ari, " + string.Join(", ", Enumerable.Range(0, 8).Select(i => $"meeting_request late{i}")), Items(news));
        Assert.Equal((12, 4), (news.GetProperty("counts").GetProperty("meeting_request").GetInt32(), news.GetProperty("moreItems").GetInt32()));
    }

    [Fact]
    public async Task Who_answered_a_request_in_the_console_is_noted_and_named()
    {
        await using var site = new Site();
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        await site.MeetingAsync("gil", "Gil Guest", DateTime.UtcNow.AddDays(9).ToString("yyyy-MM-dd"), change: b => b.CreatedAt = Ago(1));
        var console = await site.SignInAsync(marc);
        await console.PostAsJsonAsync("/api/admin/meetings/bookings/gil/approve", new { });
        await console.PostAsJsonAsync("/api/admin/meetings/bookings/gil/cancel", new { });

        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        var record = await (await claude.GetAsync("/api/assistant/look/record/meeting/gil")).JsonAsync();
        Assert.Equal("meeting_cancelled Marc Example, meeting_confirmed Marc Example, meeting_request -", string.Join(", ", record.GetProperty("history").EnumerateArray()
            .Select(h => $"{h.GetProperty("what").GetString()} {(h.TryGetProperty("who", out var who) ? who.GetString() : "-")}")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("last week")]
    [InlineData("2020-01-01")]
    [InlineData("0001-01-01")]
    [InlineData("9999-12-31")]
    [InlineData("2099-01-01")]
    public async Task A_moment_that_cannot_be_answered_for_is_refused(string? since)
    {
        await using var site = new Site();
        var claude = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        await claude.PostAsJsonAsync(Path, new { since }).RefusedAsync(400, "invalid_range");
        await AskAsync(claude, new { since = Invented.Day(-31) });
    }
}
