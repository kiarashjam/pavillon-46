using System.Net.Http.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

public sealed class NewsletterChangesTests
{
    private static Task<Newsletter> NewsletterAsync(Site site, string id, string status, Action<Newsletter>? change = null)
    {
        var newsletter = new Newsletter
        {
            Id = id, TitleFr = "Hiver", TitleEn = "Winter", BodyFr = "Bonjour à tous", BodyEn = "Hello everybody", Tag = "winter", Status = status, CreatedAt = "2026-01-05T08:00:00Z", UpdatedAt = "2026-01-05T08:00:00Z",
        };
        change?.Invoke(newsletter);
        return site.Get<INewsletterStore>().UpsertAsync(newsletter);
    }

    [Fact]
    public async Task A_send_keeps_a_newsletter_as_it_is_but_one_that_died_does_not_for_ever()
    {
        await using var site = new Site();
        var console = await site.SignInAsync(await site.AddAdminAsync("Anna"));
        await NewsletterAsync(site, "leaving", "draft", n => n.SendClaimedAtUtc = DateTime.UtcNow.ToString("o"));
        await NewsletterAsync(site, "died", "draft", n => n.SendClaimedAtUtc = DateTime.UtcNow.AddMinutes(-31).ToString("o"));

        await console.PutAsJsonAsync("/api/admin/newsletters/leaving", new { titleFr = "Neige" }).RefusedAsync(409, "send_in_progress");
        await console.PostAsJsonAsync("/api/admin/newsletters/leaving/publish", new { }).RefusedAsync(409, "send_in_progress");
        await (await console.PutAsJsonAsync("/api/admin/newsletters/died", new { titleFr = "Neige" })).JsonAsync();
    }
}
