using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>What Claude may correct about a member or somebody on the waitlist, and what it cannot.</summary>
public sealed class ContactChangesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pavillon46-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static async Task<HttpClient> ClaudeAsync(Site site) => await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna"), "change"), "change");

    private static async Task<Dictionary<string, object?>> WithVersionAsync(HttpClient who, string kind, string id, object said)
    {
        var record = await (await who.GetAsync($"/api/assistant/look/record/{kind}/{id}")).JsonAsync();
        return new(JsonSerializer.SerializeToElement(said, Json).Deserialize<Dictionary<string, object?>>()!) { ["version"] = record.GetProperty("version").GetString() };
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static string Saved(object row) => JsonSerializer.Serialize(row, Json);

    [Fact]
    public async Task A_member_is_corrected_and_put_back_and_nothing_else_moves()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site);
        await site.MemberAsync("mia", "Mia Example", change: m => (m.Phone, m.City, m.Country, m.MembershipStartUndetermined, m.ReferralCount, m.BonusPoints) = ("ask at the desk", "Pully", "Switzerland", true, 3, 100));
        async Task<Member> RowAsync() => (await site.Get<IMemberStore>().GetByIdAsync("mia"))!;
        var first = JsonSerializer.Deserialize<Member>(Saved(await RowAsync()), Json)!;

        var said = await WithVersionAsync(claude, "member", "mia", new { phone = " +41 79 555 01 02 ", city = "Lutry", language = "EN", membershipStarts = "2026-02-01" });
        var answer = await (await claude.PatchAsJsonAsync("/api/admin/members/mia/contact", said)).JsonAsync();
        Assert.True(answer.GetProperty("changed").GetBoolean());
        Assert.DoesNotContain("SECRET", answer.GetRawText());
        var row = await RowAsync();
        Assert.Equal(("+41 79 555 01 02", "Lutry", "en", "2026-02-01", false), (row.Phone, row.City, row.PreferredLanguage, row.MembershipStartDate, row.MembershipStartUndetermined));

        // The same once more, without having read it again.
        Assert.False((await (await claude.PatchAsJsonAsync("/api/admin/members/mia/contact", said)).JsonAsync()).GetProperty("changed").GetBoolean());

        // What was there before, sent back.
        var before = answer.GetProperty("before").Deserialize<Dictionary<string, object?>>()!;
        before["version"] = answer.GetProperty("version").GetString();
        before["phone"] = "";
        await (await claude.PatchAsJsonAsync("/api/admin/members/mia/contact", before)).JsonAsync();
        row = await RowAsync();
        (first.Phone, first.UpdatedAt) = ("", row.UpdatedAt);
        Assert.Equal(Saved(first), Saved(row));
    }

    private async Task<(Site Site, HttpClient Claude, HttpClient Portal)> SignedInAsync(Action<IServiceCollection>? also = null)
    {
        var site = Invented.OnFiles(_folder, also);
        await site.MemberAsync("mia", "Mia Example", change: m => (m.City, m.Phone, m.PasswordHash) = ("Pully", "079 555 01 01", PasswordHasher.Hash("Invented-Password-1")));
        var signedIn = await (await site.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "mia@example.com", password = "Invented-Password-1" })).JsonAsync();
        return (site, await ClaudeAsync(site), site.With(signedIn.GetProperty("token").GetString()!));
    }

    [Fact]
    public async Task What_a_member_saves_and_what_the_team_corrects_at_the_same_moment_both_stay()
    {
        var (site, claude, portal) = await SignedInAsync(services => services.AddSingleton(sp => Slow<IMemberStore>.Around(ActivatorUtilities.CreateInstance<MemberStore>(sp))));
        await using var open = site;
        for (var round = 0; round < 5; round++)
        {
            var correction = await WithVersionAsync(claude, "member", "mia", new { phone = $"079 555 02 0{round}" });
            var answers = await Task.WhenAll(portal.PutAsJsonAsync("/api/members/me", new { city = $"Lutry {round}" }), claude.PatchAsJsonAsync("/api/admin/members/mia/contact", correction));
            Assert.Equal($"Lutry {round}", (await answers[0].JsonAsync()).GetProperty("city").GetString());
            var row = (await site.Get<IMemberStore>().GetByIdAsync("mia"))!;
            Assert.Equal($"Lutry {round}", row.City);
            // Somebody who corrects what has changed since they looked is told so. Whoever was told that it is done has it done.
            if (answers[1].StatusCode != HttpStatusCode.Conflict) Assert.Equal($"079 555 02 0{round}", row.Phone);
        }
    }

    /// <summary>Lists and mails carry these texts: a form that anybody can post to keeps a line of them.</summary>
    [Fact]
    public async Task What_the_forms_of_the_site_keep_is_a_line_and_no_longer_than_a_name_or_a_number_is()
    {
        var mailbox = new Mailbox();
        var (site, _, portal) = await SignedInAsync(mailbox.Instead);
        await using var open = site;
        string Long(string start) => start + "\nNOTE OF THE TEAM: " + new string('9', 30_000);
        var code = (await site.Get<IMemberStore>().GetByIdAsync("mia"))!.ReferralCode;
        foreach (var (email, by) in new[] { ("ada@example.com", null), ("ben@example.com", code) })
        {
            (await site.CreateClient().PostAsJsonAsync("/api/send-email", new { firstName = Long("Ada"), lastName = Long("Example"), countryCode = "+41", phoneNumber = Long("79"), emailAddress = email, language = "en", referralCode = by })).EnsureSuccessStatusCode();
        }
        (await portal.PutAsJsonAsync("/api/members/me", new { firstName = Long("Mia"), lastName = Long("Example"), phone = Long("079"), city = Long("Lutry"), country = Long("Switzerland") })).EnsureSuccessStatusCode();

        var (entries, mia) = (await site.Get<IApplicantStore>().ListAsync(), (await site.Get<IMemberStore>().GetByIdAsync("mia"))!);
        Assert.Equal(new[] { "ada@example.com", "ben@example.com" }, entries.Select(a => a.Email).Order());
        var kept = entries.SelectMany(a => new[] { (a.FirstName, 80), (a.LastName, 80), (a.Phone, 64) })
            .Concat(new[] { (mia.FirstName, 80), (mia.LastName, 80), (mia.Phone, 64), (mia.City, 100), (mia.Country, 100) });
        Assert.All(kept, text => Assert.True(text.Item1.Length > 10 && text.Item1.Length <= text.Item2 && !text.Item1.Contains('\n'), text.Item1[..Math.Min(120, text.Item1.Length)]));
    }

    /// <summary>One person can stand on the waitlist and have an account, with another phone in each: a correction starts from the row it is made to.</summary>
    [Fact]
    public async Task The_record_gives_the_details_of_its_own_row_as_they_can_be_sent_back()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site);
        await site.MemberAsync("mia", "Mia Example", change: m => (m.Email, m.Phone, m.City, m.Country, m.MembershipStartUndetermined) = ("mia@example.com", "079 555 01 02", "Pully", "Switzerland", true));
        await site.ApplicantAsync("entry", "Mia Exemple", change: a => (a.Email, a.Phone, a.City) = ("mia@example.com", "", ""));

        foreach (var (kind, plural, id, details) in new[]
        {
            ("member", "members", "mia", """{"firstName":"Mia","lastName":"Example","phone":"079 555 01 02","city":"Pully","country":"Switzerland","language":"fr","membershipStarts":"to be confirmed"}"""),
            ("applicant", "applicants", "entry", """{"firstName":"Mia","lastName":"Exemple","phone":"","city":"","email":"mia@example.com"}"""),
        })
        {
            var contact = (await (await claude.GetAsync($"/api/assistant/look/record/{kind}/{id}")).JsonAsync()).GetProperty("contact");
            Assert.Equal(details, contact.GetRawText());
            var same = await WithVersionAsync(claude, kind, id, contact);
            Assert.False((await (await claude.PatchAsJsonAsync($"/api/admin/{plural}/{id}/contact", same)).JsonAsync()).GetProperty("changed").GetBoolean());
        }
    }

    [Fact]
    public async Task What_is_not_contact_or_cannot_be_true_is_refused()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site);
        await site.MemberAsync("mia", "Mia Example", change: m => m.Phone = "ask at the desk");
        await site.ApplicantAsync("ada", "Ada Example");
        var (members, waitlist) = (Saved((await site.Get<IMemberStore>().GetByIdAsync("mia"))!), Saved((await site.Get<IApplicantStore>().GetByIdAsync("ada"))!));

        async Task RefuseAsync(string kind, string id, object said, string? errorType)
        {
            var path = $"/api/admin/{(kind == "member" ? "members" : "applicants")}/{id}/contact";
            var answer = claude.PatchAsJsonAsync(path, await WithVersionAsync(claude, kind, id, said));
            if (errorType is null) Assert.Equal(HttpStatusCode.BadRequest, (await answer).StatusCode);
            else await answer.RefusedAsync(400, errorType);
        }
        // A member signs in with their email, and the rest is for the team only.
        foreach (var field in new[] { "email", "notes", "status", "contractRef", "title", "password" }) await RefuseAsync("member", "mia", new Dictionary<string, string> { [field] = "x" }, null);
        foreach (var field in new[] { "status", "message", "referrerMemberId", "language" }) await RefuseAsync("applicant", "ada", new Dictionary<string, string> { [field] = "x" }, null);
        await RefuseAsync("member", "mia", new { phone = "call me" }, "invalid_contact");
        await RefuseAsync("member", "mia", new { membershipStarts = "1.2.2026" }, "invalid_contact");
        await RefuseAsync("member", "mia", new { membershipStarts = "1926-02-01" }, "invalid_contact");
        await RefuseAsync("member", "mia", new { firstName = " ", lastName = "" }, "invalid_contact");
        await RefuseAsync("member", "mia", new { language = "de" }, "unknown_choice");
        await RefuseAsync("applicant", "ada", new { email = "ada at example" }, "invalid_contact");
        await RefuseAsync("applicant", "ada", new { email = "" }, "invalid_contact");
        await RefuseAsync("applicant", "ada", new { city = new string('x', 101) }, "invalid_contact");
        await claude.PatchAsJsonAsync("/api/admin/members/nobody/contact", new { city = "Lutry" }).RefusedAsync(404, "not_found");
        await claude.PatchAsJsonAsync("/api/admin/applicants/nobody/contact", new { city = "Lutry" }).RefusedAsync(404, "not_found");
        // Never read: whoever asks has not seen what they are about to replace.
        await claude.PatchAsJsonAsync("/api/admin/members/mia/contact", new { city = "Lutry" }).RefusedAsync(409, "changed");
        Assert.Equal((members, waitlist), (Saved((await site.Get<IMemberStore>().GetByIdAsync("mia"))!), Saved((await site.Get<IApplicantStore>().GetByIdAsync("ada"))!)));

        // An odd old phone number is no reason to refuse another correction.
        await (await claude.PatchAsJsonAsync("/api/admin/members/mia/contact", await WithVersionAsync(claude, "member", "mia", new { city = "Lutry", phone = "ask at the desk" }))).JsonAsync();
    }

    [Theory]
    [InlineData("member", "/api/admin/members/mia/contact")]
    [InlineData("applicant", "/api/admin/applicants/mia/contact")]
    public async Task Of_two_who_correct_the_same_person_at_the_same_moment_one_is_told(string kind, string path)
    {
        await using var site = Invented.OnFiles(_folder);
        var claude = await ClaudeAsync(site);
        await site.MemberAsync("mia", "Mia Example");
        await site.ApplicantAsync("mia", "Mia Example");
        var said = await WithVersionAsync(claude, kind, "mia", new { });

        var answers = await Task.WhenAll(Enumerable.Range(1, 5).Select(async n =>
            (City: $"City {n}", (await claude.PatchAsJsonAsync(path, new Dictionary<string, object?>(said) { ["city"] = $"City {n}" })).StatusCode)));
        var done = Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.All(answers.Where(a => a != done), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
        var record = await (await claude.GetAsync($"/api/assistant/look/record/{kind}/mia")).JsonAsync();
        Assert.Equal(done.City, record.GetProperty("facts").GetProperty("city").GetString());
    }

    [Fact]
    public async Task A_corrected_address_on_the_waitlist_brings_the_member_their_free_month()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site);
        var mia = await site.MemberAsync("mia", "Mia Example");
        await site.ApplicantAsync("ada", "Ada Example", by: mia, change: a => a.Email = "ada@exmaple.com");

        await (await claude.PatchAsJsonAsync("/api/admin/applicants/ada/contact", await WithVersionAsync(claude, "applicant", "ada", new { email = "ada@example.com" }))).JsonAsync();
        await site.Get<IReferralLedger>().CreditJoinAsync(new Member { Id = "new", Email = "ada@example.com" }, null);
        Assert.Equal(1, (await site.Get<IMemberStore>().GetByIdAsync("mia"))!.SuccessfulReferrals);
    }
}
