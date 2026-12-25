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
    public async Task What_waits_for_an_answer_comes_first_and_each_record_once()
    {
        await using var site = new Site();
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        var soon = DateTime.UtcNow.AddDays(9).ToString("yyyy-MM-dd");
        var nora = await site.MemberAsync("nora", "Nora Perrin", change: m => (m.CreatedAt, m.LastLoginAt) = (Ago(3), Ago(1)));
        await site.ApplicantAsync("ari", "Ari Applicant", change: a => a.CreatedAt = Ago(2));
        await site.ApplicantAsync("bea", "Bea Brought", by: nora, change: a => a.CreatedAt = Ago(4));
        await site.ApplicantAsync("old", "Old Applicant", change: a => a.CreatedAt = Ago(60));
        await site.MeetingAsync("open", "Oli Open", soon, change: b => b.CreatedAt = Ago(20));
        await site.MeetingAsync("answered", "Asa Answered", soon, MeetingStatuses.Booked, b => (b.CreatedAt, b.DecidedAt, b.DecidedBy) = (Ago(30), Ago(5), marc.Id));
        await site.MeetingAsync("gone", "Gil Gone", soon, MeetingStatuses.Cancelled, b => (b.CreatedAt, b.DecidedAt, b.CancelledAt) = (Ago(60), Ago(59), Ago(6)));
        await site.MeetingAsync("mine", "Mia Mine", soon, MeetingStatuses.Declined, b => (b.CreatedAt, b.DecidedAt, b.DecidedBy) = (Ago(8), Ago(7), anna.Id));

        var news = await AskAsync(claude, new { since = Ago(48) });
        Assert.Equal("meeting_request open, meeting_cancelled gone, meeting_confirmed answered, new_member nora, referral bea, waitlist ari", Items(news));
        Assert.Equal("Asked for a meeting on " + soon + " 10:00, not answered yet", news.GetProperty("items")[0].GetProperty("detail").GetString());
        Assert.Equal("Marc Example", news.GetProperty("items")[2].GetProperty("who").GetString());
        // What Anna did herself is counted, and is no news to her. Nora's sign-in is nobody's news.
        Assert.Equal("""{"meeting_request":3,"meeting_cancelled":1,"meeting_declined":1,"meeting_confirmed":1,"new_member":1,"referral":1,"waitlist":1}""", news.GetProperty("counts").GetRawText());

        var two = await AskAsync(claude, new { since = Ago(48), take = 2 });
        Assert.Equal(("meeting_request open, meeting_cancelled gone", 4), (Items(two), two.GetProperty("moreItems").GetInt32()));

        // Another colleague's answer is news to Anna; to Marc his own is not.
        var marcs = await AskAsync(await site.SessionAsync(await site.KeyAsync(marc)), new { since = Ago(48) });
        Assert.Contains("meeting_declined mine", Items(marcs));
        Assert.DoesNotContain("answered", Items(marcs));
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
    [InlineData("2099-01-01")]
    public async Task A_moment_that_cannot_be_answered_for_is_refused(string? since)
    {
        await using var site = new Site();
        var claude = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        await claude.PostAsJsonAsync(Path, new { since }).RefusedAsync(400, "invalid_range");
        await AskAsync(claude, new { since = MeetingCalendar.FormatDate(MeetingCalendar.TodayInZurich(DateTime.UtcNow).AddDays(-31)) });
    }
}
