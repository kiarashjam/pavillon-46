using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

        var team = (await (await claude.GetAsync("/api/assistant/look/record/meeting/gil")).JsonAsync()).GetProperty("team").EnumerateArray()
            .Select(who => $"{who.GetProperty("name").GetString()}: {(who.TryGetProperty("against", out var against) ? against.GetString() : "free")}{(who.TryGetProperty("takesIt", out _) ? ", takes it" : "")}").OrderBy(who => who);
        Assert.Equal(new[]
        {
            "Away Example: is away that day", "Busy Example: has another meeting too close to it, takes it", "Early Example: is there only from 07:00 to 10:30", "Marc Example: free", "Phone Example: does not meet this way",
        }, team);

        for (var twice = 0; twice < 2; twice++)
            Assert.Equal("Marc Example", (await (await claude.PostAsJsonAsync(At("gil", "host"), new { hostId = marc.Id })).JsonAsync()).GetProperty("booking").GetProperty("hostName").GetString());
        await claude.PostAsJsonAsync(At("gil", "host"), new { hostId = busy }).RefusedAsync(409, "host_busy");
        await claude.PostAsJsonAsync(At("gil", "host"), new { hostId = anna.Id }).RefusedAsync(400, "unknown_host");
        Assert.Equal(marc.Id, (await site.Get<IMeetingStore>().GetBookingAsync("gil"))!.HostId);
        Assert.Empty(mailbox.Mails);
    }
}
