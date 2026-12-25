using System.Net.Http.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>What stays closed to Claude for good is in none of the answers made for it.</summary>
public class LookSecretsTests
{
    [Fact]
    public async Task No_answer_has_a_note_a_contract_a_key_or_an_administrators_address()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        var soon = DateTime.UtcNow.AddDays(9).ToString("yyyy-MM-dd");
        var nora = await site.MemberAsync("nora", "Nora Perrin");
        await site.ApplicantAsync("ari", "Ari Applicant", by: nora);
        await site.MeetingAsync("gil", "Gil Guest", soon, MeetingStatuses.Booked, b => (b.HostId, b.HostName) = (anna.Id, "Anna Example"));
        await site.Get<IMeetingStore>().SaveSettingsAsync(new MeetingSettings { NotifyEmails = { "SECRET@example.com" } });
        await site.Get<INewsletterStore>().UpsertAsync(new Newsletter { Id = "winter", TitleEn = "Winter", CreatedByAdminId = anna.Id, SourceBrief = "SECRET", CreatedAt = Invented.On("2026-03-01") });

        var answers = new List<string>();
        foreach (var record in new[] { "member/nora", "applicant/ari", "meeting/gil", "newsletter/winter", $"colleague/{anna.Id}" })
            answers.Add(await claude.GetStringAsync($"/api/assistant/look/record/{record}"));
        foreach (var calendar in new[] { $"meetings/availability?from={soon}&to={soon}", $"admin/meetings/days?from={soon}&to={soon}", "admin/meetings/hosts", "admin/meetings/settings", "admin/meetings/bookings" })
            answers.Add(await claude.GetStringAsync($"/api/{calendar}"));
        foreach (var (list, ask) in new (string, object)[]
        {
            ("search", new { words = new[] { "nora", "ari", "gil", "winter", "anna" } }), ("people", new { }), ("meetings", new { }), ("news", new { since = DateTime.UtcNow.AddDays(-20) }),
            ("numbers", new { what = "members", by = "status" }), ("numbers", new { what = "referrals", by = "referrer" }), ("numbers", new { what = "meetings", by = "host" }), ("numbers", new { what = "newsletters" }),
        })
            answers.Add(await (await claude.PostAsJsonAsync($"/api/assistant/look/{list}", ask)).Content.ReadAsStringAsync());

        foreach (var answer in answers)
        {
            Assert.StartsWith("{\"", answer);
            Assert.DoesNotContain("errorType", answer);
            Assert.DoesNotContain("SECRET", answer, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(anna.Email, answer, StringComparison.OrdinalIgnoreCase);
        }
        // The console still shows its people whom the site writes to.
        Assert.Contains("SECRET@example.com", await (await site.SignInAsync(anna)).GetStringAsync("/api/admin/meetings/settings"));
    }
}
