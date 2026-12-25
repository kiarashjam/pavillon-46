using System.Net.Http.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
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
        await site.Get<INewsletterStore>().UpsertAsync(new Newsletter { Id = "winter", TitleEn = "Winter", CreatedByAdminId = anna.Id, SourceBrief = "SECRET", CreatedAt = Invented.On("2026-03-01") });

        var answers = new List<string>();
        foreach (var record in new[] { "member/nora", "applicant/ari", "meeting/gil", "newsletter/winter", $"colleague/{anna.Id}" })
            answers.Add(await claude.GetStringAsync($"/api/assistant/look/record/{record}"));
        foreach (var (list, ask) in new (string, object)[]
        {
            ("search", new { words = new[] { "nora", "ari", "gil", "winter", "anna" } }), ("people", new { }), ("meetings", new { }), ("news", new { since = DateTime.UtcNow.AddDays(-20) }),
            ("numbers", new { what = "members", by = "status" }), ("numbers", new { what = "referrals", by = "referrer" }), ("numbers", new { what = "meetings", by = "host" }), ("numbers", new { what = "newsletters" }),
        })
            answers.Add(await (await claude.PostAsJsonAsync($"/api/assistant/look/{list}", ask)).Content.ReadAsStringAsync());

        foreach (var answer in answers) Clean(answer, anna);
    }

    [Fact]
    public async Task Every_list_of_the_console_that_Claude_may_open_is_cut_for_it_and_whole_for_people()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var claude = await site.SessionAsync(await site.KeyAsync(anna));
        var soon = DateTime.UtcNow.AddDays(9).ToString("yyyy-MM-dd");
        await site.ApplicantAsync("ari", "Ari Applicant", by: await site.MemberAsync("nora", "Nora Perrin"));
        await site.MeetingAsync("gil", "Gil Guest", soon, MeetingStatuses.Booked, b => (b.HostId, b.HostName) = (anna.Id, "Anna Example"));
        await site.Get<IMeetingStore>().SaveSettingsAsync(new MeetingSettings { NotifyEmails = { "SECRET@example.com" } });
        NewsletterSendAudit Send() => new() { SentAt = Invented.On("2026-03-01"), Sent = 76, Failed = 1, Errors = { "The mailbox SECRET@example.com is full" } };
        await site.Get<INewsletterStore>().UpsertAsync(new Newsletter { Id = "winter", TitleEn = "Winter", LastSend = Send(), LastTestSend = Send() });

        foreach (var address in AssistantAddresses.Reading.Where(a => a.StartsWith("GET ") && !a.Contains('{')))
            Clean(await claude.GetStringAsync($"{address["GET ".Length..]}?from={soon}&to={soon}"), anna);

        var console = await site.SignInAsync(anna);
        foreach (var path in new[] { "meetings/settings", "newsletters" })
            Assert.Contains("SECRET@example.com", await console.GetStringAsync($"/api/admin/{path}"));
    }

    private static void Clean(string answer, Admin admin)
    {
        Assert.StartsWith("{\"", answer);
        Assert.DoesNotContain("errorType", answer);
        Assert.DoesNotContain("SECRET", answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(admin.Email, answer, StringComparison.OrdinalIgnoreCase);
    }
}
