using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>What Claude may do to a meeting, as the buttons of the console do it.</summary>
public sealed class MeetingChangesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pavillon46-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string At(string id, string what) => $"/api/admin/meetings/bookings/{id}/{what}";

    private static async Task<HttpClient> ClaudeAsync(Site site, Admin admin) => await site.SessionAsync(await site.KeyAsync(admin, "change"), "change");

    [Fact]
    public async Task A_meeting_is_cancelled_once_and_its_guest_hears_of_it_once()
    {
        var mailbox = new Mailbox();
        await using var site = Invented.OnFiles(_folder, mailbox.Instead);
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MeetingAsync("gil", "Gil Guest", Invented.Day(9), MeetingStatuses.Booked, b => b.Language = "en");

        // Two colleagues, or the same one twice, at the same moment.
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => claude.PostAsJsonAsync(At("gil", "cancel"), new { })));
        var done = await Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK).JsonAsync();
        Assert.True(done.GetProperty("emailed").GetBoolean());
        Assert.All(answers.Where(a => a.StatusCode != HttpStatusCode.OK), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
        await claude.PostAsJsonAsync(At("gil", "cancel"), new { }).RefusedAsync(409, "already_cancelled");

        var mail = Assert.Single(mailbox.Mails);
        Assert.Equal("gil@example.com", mail.To);
        Assert.Contains("/en/meeting", mail.Text);
    }

    [Fact]
    public async Task What_took_place_or_was_never_confirmed_is_not_cancelled()
    {
        var mailbox = new Mailbox();
        await using var site = new Site { Replace = mailbox.Instead };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MeetingAsync("past", "Old Guest", Invented.Day(-1), MeetingStatuses.Booked);
        await site.MeetingAsync("asked", "New Guest", Invented.Day(9));
        await site.MeetingAsync("declined", "No Guest", Invented.Day(9), MeetingStatuses.Declined);

        await claude.PostAsJsonAsync(At("past", "cancel"), new { }).RefusedAsync(409, "past");
        await claude.PostAsJsonAsync(At("asked", "cancel"), new { }).RefusedAsync(409, "not_confirmed");
        await claude.PostAsJsonAsync(At("declined", "cancel"), new { }).RefusedAsync(409, "already_cancelled");
        await claude.PostAsJsonAsync(At("nobody", "cancel"), new { }).RefusedAsync(404, "not_found");
        Assert.Empty(mailbox.Mails);
        Assert.True((await site.Get<IMeetingStore>().GetBookingAsync("past"))!.IsBooked());
    }

    [Fact]
    public async Task What_the_CRM_lacks_is_sent_again_once_and_not_when_it_has_it()
    {
        var leads = new Leads { Fails = true };
        await using var site = Invented.OnFiles(_folder, services => services.AddSingleton<ILeadsWebhookService>(leads));
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        // Asked for on the public page, long ago, and refused by the CRM then: no automatic try is left.
        await site.MeetingAsync("gil", "Gil Guest", Invented.Day(9), change: b => (b.CrmOrganizationId, b.CrmLeadId, b.Code, b.CrmBaseUrl) = ("", "", "", ""));
        async Task<bool> SyncedAsync() => (await (await claude.PostAsJsonAsync(At("gil", "resend"), new { })).JsonAsync()).GetProperty("synced").GetBoolean();

        Assert.False(await SyncedAsync());
        leads.Fails = false;
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SyncedAsync())), Assert.True);
        Assert.True(await SyncedAsync());
        Assert.Equal("gil@example.com", Assert.Single(leads.Sent).Email);
        await claude.PostAsJsonAsync(At("nobody", "resend"), new { }).RefusedAsync(404, "not_found");
    }

    [Fact]
    public async Task What_the_CRM_refused_goes_there_once_more_with_the_answer()
    {
        var (mailbox, leads) = (new Mailbox(), new Leads());
        await using var site = new Site { Replace = services => { mailbox.Instead(services); services.AddSingleton<ILeadsWebhookService>(leads); } };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MeetingAsync("gil", "Gil Guest", Invented.Day(9), change: b => (b.CrmOrganizationId, b.CrmLeadId, b.Code, b.CrmBaseUrl) = ("", "", "", ""));
        async Task<string?> CrmAsync() => (await (await claude.GetAsync("/api/assistant/look/record/meeting/gil")).JsonAsync()).GetProperty("facts").GetProperty("crm").GetString();

        Assert.Equal("not in the CRM: it was refused, and is sent again only by hand or when somebody answers or cancels it", await CrmAsync());
        Assert.True((await claude.PostAsJsonAsync(At("gil", "approve"), new { })).IsSuccessStatusCode);
        // It is sent beside the answer.
        for (var i = 0; i < 100 && await CrmAsync() != "in the CRM as a new lead, without the answer"; i++) await Task.Delay(50);
        Assert.Equal("in the CRM as a new lead, without the answer", await CrmAsync());
        Assert.Single(leads.Sent);
    }

    [Theory]
    [InlineData("", false, "not in the CRM yet")]
    [InlineData("2026-12-01T09:00:00Z", false, "in the CRM, but what changed since is not there yet")]
    [InlineData("2026-12-01T09:00:00Z", true, "in the CRM, but what changed since was refused there, and is sent again only by hand or when somebody answers or cancels it")]
    public async Task What_the_CRM_has_heard_of_before_is_not_called_missing_there(string sent, bool refused, string words)
    {
        await using var site = new Site();
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MeetingAsync("gil", "Gil Guest", Invented.Day(9), MeetingStatuses.Booked, b => (b.CrmSyncedAt, b.CrmSyncedStatus, b.CrmHalted) = (sent, sent == "" ? "" : MeetingStatuses.Requested, refused));
        await site.MeetingAsync("ida", "Ida Guest", Invented.Day(9), change: b => (b.CrmSyncedAt, b.CrmSyncedStatus) = ("2026-12-01T09:00:00Z", b.Status));

        async Task<string?> CrmAsync(string id) => (await (await claude.GetAsync($"/api/assistant/look/record/meeting/{id}")).JsonAsync()).GetProperty("facts").GetProperty("crm").GetString();
        Assert.Equal((words, "in the CRM"), (await CrmAsync("gil"), await CrmAsync("ida")));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("an-invented-secret-of-more-than-32-letters", true)]
    public async Task The_settings_say_whether_the_CRM_is_told_of_an_answer(string secret, bool told)
    {
        await using var site = new Site { Replace = services => services.PostConfigure<CadenceOptions>(o => o.OnboardingSecret = secret) };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        Assert.Equal(told, (await (await claude.GetAsync("/api/admin/meetings/settings")).JsonAsync()).GetProperty("tellsCrm").GetBoolean());
    }

    [Fact]
    public async Task A_booking_link_goes_once_to_the_address_on_the_record_and_books_in_that_name()
    {
        var mailbox = new Mailbox();
        await using var site = new Site { Replace = mailbox.Instead };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MemberAsync("mia", "Mia Example");
        await site.ApplicantAsync("ada", "Ada Example", change: a => a.PreferredLanguage = "en");
        Task<HttpResponseMessage> SendAsync(string kind, string id) => claude.PostAsJsonAsync("/api/admin/meetings/booking-links", new { kind, id });

        mailbox.Fails = true;
        Assert.False((await (await SendAsync("member", "mia")).JsonAsync()).GetProperty("sent").GetBoolean());
        mailbox.Fails = false;
        // The same twice, or two colleagues, at the same moment. What failed before does not count.
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync("member", "mia")));
        var done = await Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK).JsonAsync();
        Assert.Equal((true, "fr", Invented.Day(30)), (done.GetProperty("sent").GetBoolean(), done.GetProperty("language").GetString(), done.GetProperty("validUntil").GetString()));
        await SendAsync("member", "mia").RefusedAsync(409, "sent_already");
        await (await SendAsync("applicant", "ada")).JsonAsync();

        Assert.Equal(new[] { "mia@example.com", "ada@example.com" }, mailbox.Mails.Select(mail => mail.To));
        Assert.Contains("/rendez-vous?link=", mailbox.Mails[0].Text);
        var token = System.Text.RegularExpressions.Regex.Match(mailbox.Mails[1].Text, @"/en/meeting\?link=(\S+)").Groups[1].Value;
        var link = await (await site.CreateClient().GetAsync($"/api/meetings/booking-link?token={token}")).JsonAsync();
        Assert.Equal((true, "Ada", "ada@example.com"), (link.GetProperty("valid").GetBoolean(), link.GetProperty("firstName").GetString(), link.GetProperty("email").GetString()));
    }

    [Fact]
    public async Task Who_was_turned_down_or_has_no_address_gets_no_booking_link()
    {
        var mailbox = new Mailbox();
        await using var site = new Site { Replace = mailbox.Instead };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MemberAsync("mia", "Mia Example");
        await site.MemberAsync("closed", "Cleo Example", change: m => m.Status = "suspended");
        await site.ApplicantAsync("ada", "Ada Example", change: a => a.Status = "declined");
        await site.ApplicantAsync("tom", "Tom Example", change: a => a.Email = "");
        Task<HttpResponseMessage> SendAsync(object body) => claude.PostAsJsonAsync("/api/admin/meetings/booking-links", body);

        await SendAsync(new { kind = "member", id = "closed" }).RefusedAsync(409, "not_active");
        await SendAsync(new { kind = "applicant", id = "ada" }).RefusedAsync(409, "declined");
        await SendAsync(new { kind = "applicant", id = "tom" }).RefusedAsync(409, "no_email");
        await SendAsync(new { kind = "applicant", id = "mia" }).RefusedAsync(404, "not_found");
        await SendAsync(new { kind = "member" }).RefusedAsync(404, "not_found");
        await SendAsync(new { kind = "guest", id = "mia" }).RefusedAsync(400, "unknown_choice");
        await SendAsync(new { id = "mia" }).RefusedAsync(400, "unknown_choice");
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(new { kind = "member", id = "mia", email = "other@example.com" })).StatusCode);
        async Task<bool> SendsEmailsAsync() => (await (await claude.GetAsync("/api/admin/meetings/settings")).JsonAsync()).GetProperty("sendsEmails").GetBoolean();
        Assert.True(await SendsEmailsAsync());
        mailbox.IsConfigured = false;
        await SendAsync(new { kind = "member", id = "mia" }).RefusedAsync(409, "email_not_configured");
        Assert.False(await SendsEmailsAsync(), "Whoever is asked for a yes has to know before that no guest will be told.");
        Assert.Empty(mailbox.Mails);
    }

    [Fact]
    public async Task A_site_that_cannot_sign_a_booking_link_says_so()
    {
        var mailbox = new Mailbox();
        await using var site = new Site { Replace = services => { mailbox.Instead(services); services.PostConfigure<MeetingOptions>(o => o.LinkSecret = "too short"); } };
        var claude = await ClaudeAsync(site, await site.AddAdminAsync("Anna"));
        await site.MemberAsync("mia", "Mia Example");

        Assert.False((await (await claude.GetAsync("/api/admin/meetings/settings")).JsonAsync()).GetProperty("bookingLinksAvailable").GetBoolean());
        await claude.PostAsJsonAsync("/api/admin/meetings/booking-links", new { kind = "member", id = "mia" }).RefusedAsync(409, "links_unavailable");
        Assert.Empty(mailbox.Mails);
    }

    [Fact]
    public async Task The_record_says_who_could_take_a_meeting_and_nobody_is_told_who_does()
    {
        var mailbox = new Mailbox();
        await using var site = new Site { Replace = mailbox.Instead };
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        var claude = await ClaudeAsync(site, anna);
        var day = Invented.Day(9);
        var always = Enumerable.Range(1, 7).Select(d => new MeetingWeekday { Day = d, Open = true, From = "09:00", To = "17:00" }).ToList();
        async Task<string> HostAsync(string name, Action<MeetingHost>? change = null)
        {
            var host = new MeetingHost { Id = (await site.AddAdminAsync(name)).Id, Weekdays = always };
            change?.Invoke(host);
            await site.Get<IMeetingStore>().SaveHostAsync(host);
            return host.Id;
        }
        await site.Get<IMeetingStore>().SaveHostAsync(new MeetingHost { Id = marc.Id, Weekdays = always });
        var busy = await HostAsync("Busy");
        await HostAsync("Away", h => h.Days.Add(new MeetingHostDay { Date = day }));
        await HostAsync("Early", h => h.Days.Add(new MeetingHostDay { Date = day, Available = true, From = "07:00", To = "10:30" }));
        await HostAsync("Phone", h => h.MeetingTypes = new() { MeetingKinds.Phone });
        await HostAsync("Off", h => h.Active = false);
        await site.MeetingAsync("gil", "Gil Guest", day, MeetingStatuses.Booked, b => b.HostId = busy);
        await site.MeetingAsync("other", "Oli Other", day, change: b => (b.HostId, b.Time) = (busy, "10:50"));

        var record = await (await claude.GetAsync("/api/assistant/look/record/meeting/gil")).JsonAsync();
        var team = record.GetProperty("team").EnumerateArray()
            .Select(who => $"{who.GetProperty("name").GetString()}: {(who.TryGetProperty("against", out var against) ? against.GetString() : "free")}{(who.TryGetProperty("takesIt", out _) ? ", takes it" : "")}").OrderBy(who => who);
        Assert.Equal(new[]
        {
            "Away Example: is away that day", "Busy Example: has another meeting too close to it, takes it", "Early Example: is there only from 07:00 to 10:30", "Marc Example: free", "Phone Example: does not meet this way",
        }, team);
        var facts = record.GetProperty("facts");
        Assert.Equal("""has another meeting too close to it: ["Marc Example"]""", $"{facts.GetProperty("hostAgainst").GetString()}: {facts.GetProperty("couldTake").GetRawText()}");
        Assert.Equal(new[] { "Away Example", "Early Example", "Phone Example" }, facts.GetProperty("whyNot").EnumerateArray().Select(no => no.GetProperty("name").GetString()).Order());

        for (var twice = 0; twice < 2; twice++)
            Assert.Equal("Marc Example", (await (await claude.PostAsJsonAsync(At("gil", "host"), new { hostId = marc.Id })).JsonAsync()).GetProperty("booking").GetProperty("hostName").GetString());
        await claude.PostAsJsonAsync(At("gil", "host"), new { hostId = busy }).RefusedAsync(409, "host_busy");
        await claude.PostAsJsonAsync(At("gil", "host"), new { hostId = anna.Id }).RefusedAsync(400, "unknown_host");
        Assert.Equal(marc.Id, (await site.Get<IMeetingStore>().GetBookingAsync("gil"))!.HostId);
        Assert.Empty(mailbox.Mails);
    }
}
