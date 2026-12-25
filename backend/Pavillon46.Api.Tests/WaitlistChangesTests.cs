using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>What Claude may do on the waitlist, and what a member gets for a person they referred.</summary>
public sealed class WaitlistChangesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pavillon46-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static async Task<HttpClient> ClaudeAsync(Site site, Admin admin) => await site.SessionAsync(await site.KeyAsync(admin, "change"), "change");

    private static Task<HttpResponseMessage> AnswerAsync(HttpClient who, string id, string expected, string status) =>
        who.PutAsJsonAsync($"/api/admin/applicants/{id}/status", new { status, expected });

    private static async Task<(int Accepted, int Points, int FreeMonths)> HasAsync(Site site, HttpClient who, string member)
    {
        var row = (await site.Get<IMemberStore>().GetByIdAsync(member))!;
        var record = await (await who.GetAsync($"/api/assistant/look/record/member/{member}")).JsonAsync();
        return (row.SuccessfulReferrals, row.BonusPoints, record.GetProperty("facts").GetProperty("freeMonths").GetInt32());
    }

    [Fact]
    public async Task A_person_is_accepted_once_and_brings_their_member_one_free_month()
    {
        var mailbox = new Mailbox();
        await using var site = Invented.OnFiles(_folder, mailbox.Instead);
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        var mia = await site.MemberAsync("mia", "Mia Example");
        await site.ApplicantAsync("ada", "Ada Example", by: mia);

        // Colleagues who answer at the same moment.
        var answers = await Task.WhenAll((await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => AnswerAsync(claude, "ada", "pending", "accepted")))).Select(a => a.JsonAsync()));
        var first = Assert.Single(answers, a => a.GetProperty("changed").GetBoolean());
        Assert.True(first.GetProperty("rewarded").GetBoolean());
        Assert.Equal("pending", first.GetProperty("before").GetString());
        Assert.All(answers.Except(new[] { first }), a => Assert.False(a.GetProperty("rewarded").GetBoolean()));
        Assert.Equal((1, 100, 1), await HasAsync(site, claude, "mia"));

        // Taken back, the free month is gone from the portal. Accepted again, it is back, and is not counted a second time.
        Assert.True((await (await AnswerAsync(claude, "ada", "accepted", "reviewing")).JsonAsync()).GetProperty("changed").GetBoolean());
        Assert.Equal((1, 100, 0), await HasAsync(site, claude, "mia"));
        Assert.False((await (await AnswerAsync(claude, "ada", "reviewing", "accepted")).JsonAsync()).GetProperty("rewarded").GetBoolean());
        Assert.Equal((1, 100, 1), await HasAsync(site, claude, "mia"));
        Assert.Empty(mailbox.Mails);
    }

    /// <summary>The club decides who is credited when somebody joins. An answer that was taken back before is no reason to credit the one it had named.</summary>
    [Fact]
    public async Task An_answer_that_was_taken_back_credits_nobody_when_they_join()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        var (mia, ben) = (await site.MemberAsync("mia", "Mia Example"), await site.MemberAsync("ben", "Ben Example"));
        await site.ApplicantAsync("ada", "Ada Example", by: mia);
        await site.ApplicantAsync("ada2", "Ada Example", by: ben, change: a => a.Email = "ada@example.com");
        await site.ApplicantAsync("tom", "Tom Example", by: mia);
        foreach (var id in new[] { "ada", "tom" })
        {
            await (await AnswerAsync(claude, id, "pending", "accepted")).JsonAsync();
            await (await AnswerAsync(claude, id, "accepted", "pending")).JsonAsync();
        }

        Assert.True(await site.Get<IReferralLedger>().CreditJoinAsync(new Member { Id = "new", Email = "ada@example.com" }, new CadenceReferrer { Email = ben.Email }));
        Assert.True(await site.Get<IReferralLedger>().CreditJoinAsync(new Member { Id = "new2", Email = "tom@example.com" }, null));

        var states = (await site.Get<IApplicantStore>().ListAsync()).ToDictionary(a => a.Id, a => a.Status);
        Assert.Equal(("declined", "accepted", "accepted"), (states["ada"], states["ada2"], states["tom"]));
        Assert.Equal((1, 100, 1), await HasAsync(site, claude, "ben"));
        // Counted when they were accepted the first time, and not once more.
        Assert.Equal((2, 200, 1), await HasAsync(site, claude, "mia"));
    }

    /// <summary>What a member typed is all that their portal shows of somebody who was on the waitlist before. The club's own note takes its place when the club did it.</summary>
    [Fact]
    public async Task A_referral_from_the_crm_shows_the_member_nothing_that_the_person_wrote()
    {
        await using var site = new Site();
        var mia = await site.MemberAsync("mia", "Mia Example");
        await site.ApplicantAsync("ada", "Ada Example", "2026-01-02", change: a => (a.City, a.Message) = ("Lutry", "Only for the club"));

        Assert.True(await site.Get<IReferralLedger>().CreditJoinAsync(new Member { Id = "new", FirstName = "Ada", LastName = "Example", Email = "ada@example.com" }, new CadenceReferrer { Email = mia.Email }));

        var row = (await site.Get<IApplicantStore>().ListAsync()).Single();
        Assert.Equal(("accepted", "Only for the club"), (row.Status, row.Message));
        var shown = JsonSerializer.Serialize(ApplicantDto.ForReferrer(row));
        Assert.Contains(Applicant.ReferredInTheCrm, shown);
        Assert.DoesNotContain("Only for the club", shown);
        Assert.DoesNotContain("Lutry", shown);
    }

    [Fact]
    public async Task An_answer_that_a_colleague_gave_meanwhile_stays()
    {
        await using var site = new Site();
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        var (claude, other) = (await ClaudeAsync(site, anna), await ClaudeAsync(site, marc));
        await site.ApplicantAsync("ada", "Ada Example");
        await (await AnswerAsync(other, "ada", "pending", "reviewing")).JsonAsync();

        await AnswerAsync(claude, "ada", "pending", "declined").RefusedAsync(409, "changed");
        // This sentence is read by the person.
        Assert.Contains("It is under review now.", await (await AnswerAsync(claude, "ada", "pending", "declined")).Content.ReadAsStringAsync());
        await AnswerAsync(claude, "ada", "reviewing", "hired").RefusedAsync(400, "unknown_choice");
        await claude.PutAsJsonAsync("/api/admin/applicants/ada/status", new { status = "declined" }).RefusedAsync(400, "unknown_choice");
        await AnswerAsync(claude, "nobody", "pending", "declined").RefusedAsync(404, "not_found");
        // Only the answer: who else the person is, is not changed through this address.
        Assert.Equal(HttpStatusCode.BadRequest, (await claude.PutAsJsonAsync("/api/admin/applicants/ada/status", new { status = "declined", expected = "reviewing", email = "other@example.com" })).StatusCode);

        var history = (await (await claude.GetAsync("/api/assistant/look/record/applicant/ada")).JsonAsync()).GetProperty("history").EnumerateArray().Select(h => h.GetProperty("text").GetString());
        Assert.Equal(new[] { "Under review", "Joined the waitlist" }, history);
        // News for Anna, and not for Marc, who did it.
        async Task<IEnumerable<string>> NewsAsync(HttpClient who) =>
            (await (await who.PostAsJsonAsync("/api/assistant/look/news", new { since = Invented.Day(0) })).JsonAsync()).GetProperty("items").EnumerateArray()
                .Select(i => $"{i.GetProperty("what").GetString()} {i.GetProperty("who").GetString()}");
        Assert.Equal(new[] { "waitlist_under_review Marc Example" }, await NewsAsync(claude));
        Assert.Empty(await NewsAsync(other));
    }

    [Fact]
    public async Task One_person_brings_one_free_month_to_one_member()
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        var (mia, ben) = (await site.MemberAsync("mia", "Mia Example"), await site.MemberAsync("ben", "Ben Example"));
        await site.ApplicantAsync("ada", "Ada Example", by: mia);
        await site.ApplicantAsync("ada2", "Ada Example", by: ben, change: a => a.Email = "ADA@example.com ");
        // Referred by phone only: two people without an address are not the same person.
        await site.ApplicantAsync("tom", "Tom Example", by: ben, change: a => a.Email = "");
        await site.ApplicantAsync("tim", "Tim Example", by: mia, change: a => a.Email = "");

        foreach (var id in new[] { "ada", "tom", "tim" }) await (await AnswerAsync(claude, id, "pending", "accepted")).JsonAsync();
        await AnswerAsync(claude, "ada2", "pending", "accepted").RefusedAsync(409, "already_credited");
        Assert.Equal((2, 200, 2), await HasAsync(site, claude, "mia"));
        Assert.Equal((1, 100, 1), await HasAsync(site, claude, "ben"));
    }

    [Fact]
    public async Task A_referral_by_word_of_mouth_is_one_entry_and_one_lead_and_nobody_is_written_to()
    {
        var (mailbox, leads) = (new Mailbox(), new Leads());
        await using var site = Invented.OnFiles(_folder, services => { mailbox.Instead(services); services.AddSingleton<ILeadsWebhookService>(leads); });
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MemberAsync("mia", "Mia Example");
        await site.MemberAsync("ben", "Ben Example");
        async Task<JsonElement> ReferAsync(string by, string first, string email) =>
            await (await claude.PostAsJsonAsync("/api/admin/referrals", new { memberId = by, firstName = first, lastName = "Example", email, language = "en" })).JsonAsync();
        async Task<List<Applicant>> EntriesAsync() => (await site.Get<IApplicantStore>().ListAsync()).OrderBy(a => a.CreatedAt, StringComparer.Ordinal).ToList();

        // The same twice, or two colleagues, at the same moment.
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ReferAsync("mia", "Tom", "tom@example.com")));
        var first = Assert.Single(answers, a => a.GetProperty("changed").GetBoolean());
        Assert.Equal((true, true, "Mia Example", "pending"), (first.GetProperty("newEntry").GetBoolean(), first.GetProperty("crmTold").GetBoolean(), first.GetProperty("referredBy").GetString(), first.GetProperty("status").GetString()));
        var entry = Assert.Single(await EntriesAsync());
        Assert.All(answers, a => Assert.Equal(entry.Id, a.GetProperty("id").GetString()));
        Assert.Equal(("Tom Example", "tom@example.com", "mia", "en"), ($"{entry.FirstName} {entry.LastName}", entry.Email, entry.ReferrerMemberId, entry.PreferredLanguage));
        Assert.Equal(new LeadPayload("Tom Example", "tom@example.com", "", "", "Referral from pavillon46.ch", "Mia Example", "mia@example.com", "P46-MIA", "en"), Assert.Single(leads.Sent));
        Assert.Equal(1, (await site.Get<IMemberStore>().GetByIdAsync("mia"))!.ReferralCount);

        // Ben referred him too: the team decides in the CRM who is credited, so both are said.
        var second = await ReferAsync("ben", "Tom", "TOM@example.com");
        Assert.Equal("Mia Example", Assert.Single(second.GetProperty("alsoReferredBy").EnumerateArray()).GetString());

        // On the waitlist already, alone: that entry is the referral now. And without the CRM the referral still counts.
        await site.ApplicantAsync("ada", "Ada Example");
        leads.Fails = true;
        var third = await ReferAsync("mia", "Ada", "ada@example.com");
        Assert.Equal(("ada", true, false, false), (third.GetProperty("id").GetString(), third.GetProperty("changed").GetBoolean(), third.GetProperty("newEntry").GetBoolean(), third.GetProperty("crmTold").GetBoolean()));
        Assert.Equal(3, (await EntriesAsync()).Count);
        Assert.Equal(2, leads.Sent.Count);
        Assert.Empty(mailbox.Mails);
    }

    [Fact]
    public async Task A_referral_that_could_never_be_credited_is_refused()
    {
        var leads = new Leads();
        await using var site = new Site { Replace = services => services.AddSingleton<ILeadsWebhookService>(leads) };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MemberAsync("mia", "Mia Example");
        await site.MemberAsync("ben", "Ben Example");
        Task<HttpResponseMessage> ReferAsync(object body) => claude.PostAsJsonAsync("/api/admin/referrals", body);

        await ReferAsync(new { memberId = "mia", firstName = "Tom", phone = "+41 79 555 01 02" }).RefusedAsync(400, "invalid_contact");
        // A phone number would not help: so it does not ask for one.
        Assert.Contains("An email address is needed", await (await ReferAsync(new { memberId = "mia", firstName = "Tom" })).Content.ReadAsStringAsync());
        await ReferAsync(new { memberId = "mia", email = "tom@example.com" }).RefusedAsync(400, "invalid_contact");
        await ReferAsync(new { memberId = "mia", firstName = "Tom", email = "tom at example" }).RefusedAsync(400, "invalid_contact");
        await ReferAsync(new { memberId = "mia", firstName = "Tom", email = "tom@example.com", language = "de" }).RefusedAsync(400, "unknown_choice");
        await ReferAsync(new { memberId = "nobody", firstName = "Tom", email = "tom@example.com" }).RefusedAsync(404, "not_found");
        await ReferAsync(new { memberId = "mia", firstName = "Ben", email = "ben@example.com" }).RefusedAsync(409, "already_member");
        await ReferAsync(new { memberId = "mia", firstName = "Mia", email = "mia@example.com" }).RefusedAsync(409, "already_member");
        Assert.Equal(HttpStatusCode.BadRequest, (await ReferAsync(new { memberId = "mia", firstName = "Tom", email = "tom@example.com", status = "accepted" })).StatusCode);
        Assert.Empty(await site.Get<IApplicantStore>().ListAsync());
        Assert.Empty(leads.Sent);
    }

    [Fact]
    public async Task Changes_that_meet_all_stay()
    {
        await using var site = Invented.OnFiles(_folder, services => services.AddSingleton(sp => Slow<IApplicantStore>.Around(ActivatorUtilities.CreateInstance<ApplicantStore>(sp))));
        var anna = await site.AddAdminAsync("Anna");
        var (claude, console) = (await ClaudeAsync(site, anna), await site.SignInAsync(anna));
        var mia = await site.MemberAsync("mia", "Mia Example");
        var ids = Enumerable.Range(1, 6).Select(n => $"p{n}").ToList();
        foreach (var id in ids) await site.ApplicantAsync(id, "Pia Example", by: mia);
        var ledger = site.Get<IReferralLedger>();

        // For each person: Claude accepts, a colleague corrects the city, and the CRM says that they signed. Meanwhile Mia refers somebody else.
        await Task.WhenAll(ids.SelectMany(id => new Task[]
        {
            AnswerAsync(claude, id, "pending", "accepted"),
            console.PatchAsJsonAsync($"/api/admin/applicants/{id}", new { city = "Lutry" }),
            ledger.CreditJoinAsync(new Member { Id = $"new-{id}", Email = $"{id}@example.com" }, null),
            ledger.RecordPendingAsync(mia, "Nia", "Example", $"nia-{id}@example.com", "", "fr"),
        }));

        var rows = (await site.Get<IApplicantStore>().ListAsync()).Where(a => ids.Contains(a.Id)).ToList();
        Assert.All(rows, a => Assert.Equal(("accepted", "Lutry", true), (a.Status, a.City, a.BonusAwarded)));
        Assert.Equal((6, 600, 6), await HasAsync(site, claude, "mia"));
        Assert.Equal(6, (await site.Get<IMemberStore>().GetByIdAsync("mia"))!.ReferralCount);
    }
}
