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
}
