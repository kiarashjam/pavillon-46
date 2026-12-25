using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>What Claude may do to a newsletter: the words of a draft, and a test to the person who asks. Never to members.</summary>
public sealed class NewsletterChangesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pavillon46-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static async Task<HttpClient> ClaudeAsync(Site site, Admin admin) => await site.SessionAsync(await site.KeyAsync(admin, "change"), "change");

    private static Task<Newsletter> NewsletterAsync(Site site, string id, string status, Action<Newsletter>? change = null)
    {
        var newsletter = new Newsletter
        {
            Id = id, TitleFr = "Hiver", TitleEn = "Winter", BodyFr = "Bonjour à tous", BodyEn = "Hello everybody", Tag = "winter", Status = status, CreatedAt = "2026-01-05T08:00:00Z", UpdatedAt = "2026-01-05T08:00:00Z",
        };
        change?.Invoke(newsletter);
        return site.Get<INewsletterStore>().UpsertAsync(newsletter);
    }

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient who, string id, object words) => who.PutAsJsonAsync($"/api/admin/newsletters/{id}/draft", words);

    private static async Task<(string Version, string Fr, string En)> ReadAsync(HttpClient who, string id)
    {
        var record = await (await who.GetAsync($"/api/assistant/look/record/newsletter/{id}")).JsonAsync();
        return (record.GetProperty("version").GetString()!, record.GetProperty("text").GetProperty("fr").GetString()!, record.GetProperty("text").GetProperty("en").GetString()!);
    }

    [Fact]
    public async Task A_draft_is_changed_only_as_it_was_read()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var (claude, console) = (await ClaudeAsync(site, anna), await site.SignInAsync(anna));
        await NewsletterAsync(site, "n1", "draft");
        var read = await ReadAsync(claude, "n1");

        var changed = await (await ChangeAsync(claude, "n1", new { version = read.Version, titleEn = "Snow", bodyEn = "Hello again" })).JsonAsync();
        Assert.True(changed.GetProperty("changed").GetBoolean());
        Assert.Equal(("Winter", "Hello everybody"), (changed.GetProperty("before").GetProperty("titleEn").GetString(), changed.GetProperty("before").GetProperty("bodyEn").GetString()));
        var now = await ReadAsync(claude, "n1");
        Assert.Equal((changed.GetProperty("version").GetString(), "Bonjour à tous", "Hello again"), now);

        // The same request once more changes nothing and is no conflict. Other words need the new version.
        Assert.False((await (await ChangeAsync(claude, "n1", new { version = read.Version, titleEn = "Snow", bodyEn = "Hello again" })).JsonAsync()).GetProperty("changed").GetBoolean());
        await ChangeAsync(claude, "n1", new { version = read.Version, bodyEn = "Something else" }).RefusedAsync(409, "changed");
        await ChangeAsync(claude, "n1", new { bodyEn = "Something else" }).RefusedAsync(409, "changed");

        // A colleague saved in the editor.
        await (await console.PutAsJsonAsync("/api/admin/newsletters/n1", new { bodyFr = "Bonsoir" })).JsonAsync();
        await ChangeAsync(claude, "n1", new { version = now.Version, bodyFr = "Salut" }).RefusedAsync(409, "changed");
        Assert.Equal(("Bonsoir", "Hello again"), ((await ReadAsync(claude, "n1")).Fr, (await ReadAsync(claude, "n1")).En));

        var version = (await ReadAsync(claude, "n1")).Version;
        await ChangeAsync(claude, "n1", new { version, titleFr = " " }).RefusedAsync(400, "invalid_text");
        await ChangeAsync(claude, "n1", new { version, bodyFr = new string('a', 10_001) }).RefusedAsync(400, "invalid_text");
        Assert.Equal(HttpStatusCode.BadRequest, (await ChangeAsync(claude, "n1", new { version, titleFr = "Neige", status = "published" })).StatusCode);
        await ChangeAsync(claude, "nobody", new { version, titleFr = "Neige" }).RefusedAsync(404, "not_found");
        Assert.Equal((version, "Bonsoir", "Hello again"), await ReadAsync(claude, "n1"));
    }

    [Fact]
    public async Task What_members_see_or_get_right_now_is_not_changed()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await NewsletterAsync(site, "published", "published");
        await NewsletterAsync(site, "sent", "sent");
        await NewsletterAsync(site, "leaving", "draft", n => n.SendClaimedAtUtc = DateTime.UtcNow.ToString("o"));

        foreach (var (id, refusal) in new[] { ("published", "not_draft"), ("sent", "not_draft"), ("leaving", "send_in_progress") })
        {
            var read = await ReadAsync(claude, id);
            await ChangeAsync(claude, id, new { version = read.Version, bodyFr = "Autre chose" }).RefusedAsync(409, refusal);
            Assert.Equal(read, await ReadAsync(claude, id));
        }
    }

    [Fact]
    public async Task A_test_goes_to_the_administrator_who_asks_and_to_no_member()
    {
        var outbox = new Outbox();
        await using var site = new Site { Replace = outbox.Instead };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MemberAsync("mia", "Mia Example");
        // Published: like this, /send without an address would mail every member.
        await NewsletterAsync(site, "n1", "published");
        await NewsletterAsync(site, "leaving", "published", n => n.SendClaimedAtUtc = DateTime.UtcNow.ToString("o"));
        Task<HttpResponseMessage> TestAsync(string id, object body) => claude.PostAsJsonAsync($"/api/admin/newsletters/{id}/test-to-me", body);

        foreach (var language in new[] { "en", "fr" })
        {
            var said = await (await TestAsync("n1", new { language })).JsonAsync();
            Assert.Equal(("anna@example.com", language, true), (said.GetProperty("to").GetString(), said.GetProperty("language").GetString(), said.GetProperty("sent").GetBoolean()));
        }
        Assert.All(outbox.Mails, mail => Assert.Equal(new[] { "anna@example.com" }, mail.To));
        Assert.Equal(new[] { "[Test] Winter", "[Test] Hiver" }, outbox.Mails.Select(mail => mail.Subject));
        Assert.Contains("Hello everybody", outbox.Mails[0].Text);
        Assert.Contains("Bonjour à tous", outbox.Mails[1].Text);

        await TestAsync("n1", new { }).RefusedAsync(400, "unknown_choice");
        await TestAsync("n1", new { language = "de" }).RefusedAsync(400, "unknown_choice");
        await TestAsync("nobody", new { language = "en" }).RefusedAsync(404, "not_found");
        // Not while it goes to the members.
        await TestAsync("leaving", new { language = "en" }).RefusedAsync(409, "send_already_in_progress");
        Assert.Equal(HttpStatusCode.BadRequest, (await TestAsync("n1", new { language = "en", testEmails = new[] { "mia@example.com" } })).StatusCode);
        Assert.Equal(2, outbox.Mails.Count);
        var row = (await site.Get<INewsletterStore>().GetByIdAsync("n1"))!;
        Assert.Equal(("published", null, null), (row.Status, row.LastSend, row.SendClaimedAtUtc));

        outbox.Answer = HttpStatusCode.Unauthorized;
        var failed = await (await TestAsync("n1", new { language = "en" })).JsonAsync();
        Assert.False(failed.GetProperty("sent").GetBoolean());
        Assert.DoesNotContain("SECRET", failed.GetRawText());

        // Ten within an hour, those that failed too.
        outbox.Answer = HttpStatusCode.Accepted;
        for (var n = 5; n <= 10; n++) await (await TestAsync("n1", new { language = "en" })).JsonAsync();
        await TestAsync("n1", new { language = "en" }).RefusedAsync(429, "too_many_tests");
    }

    [Fact]
    public async Task A_site_without_mail_says_so()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await NewsletterAsync(site, "n1", "draft");
        await claude.PostAsJsonAsync("/api/admin/newsletters/n1/test-to-me", new { language = "en" }).RefusedAsync(409, "email_not_configured");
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

    [Fact]
    public async Task Of_two_who_change_a_draft_at_the_same_moment_one_is_told()
    {
        await using var site = Invented.OnFiles(_folder);
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await NewsletterAsync(site, "n1", "draft");
        var read = await ReadAsync(claude, "n1");

        var texts = Enumerable.Range(1, 6).Select(n => $"Text {n}").ToList();
        var answers = await Task.WhenAll(texts.Select(bodyEn => ChangeAsync(claude, "n1", new { version = read.Version, bodyEn })));
        var saved = Assert.Single(texts.Zip(answers), pair => pair.Second.StatusCode == HttpStatusCode.OK);
        Assert.All(answers.Except(new[] { saved.Second }), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
        Assert.Equal(saved.First, (await ReadAsync(claude, "n1")).En);

        // And back: the answer has all that is needed.
        var answer = await saved.Second.JsonAsync();
        var back = JsonSerializer.Deserialize<Dictionary<string, string>>(answer.GetProperty("before"))!;
        back["version"] = answer.GetProperty("version").GetString()!;
        await (await ChangeAsync(claude, "n1", back)).JsonAsync();
        Assert.Equal((read.Fr, read.En), ((await ReadAsync(claude, "n1")).Fr, (await ReadAsync(claude, "n1")).En));
    }
}
