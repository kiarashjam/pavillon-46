using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>PUT /api/admin/meetings/days and its preview: opening, closing and who is there, for many dates at once.</summary>
public sealed class CalendarChangeTests : IDisposable
{
    private const string Path = "/api/admin/meetings/days";
    private readonly string _folder = Directory.CreateTempSubdirectory("pavillon46-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // A Monday far enough away for every rule: a day's notice, sixty days ahead.
    private static readonly DateOnly Monday = MeetingCalendar.TodayInZurich(DateTime.UtcNow).AddDays(14 - (int)MeetingCalendar.TodayInZurich(DateTime.UtcNow).DayOfWeek + 1);

    private static string On(int day) => MeetingCalendar.FormatDate(Monday.AddDays(day));

    private static async Task<(HttpClient Claude, Admin Anna, Admin Marc)> TeamAsync(Site site)
    {
        var (anna, marc) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Marc"));
        foreach (var admin in new[] { anna, marc })
            await site.Get<IMeetingStore>().SaveHostAsync(new MeetingHost { Id = admin.Id, Name = "From before" });
        return (await site.SessionAsync(await site.KeyAsync(anna, "change"), "change"), anna, marc);
    }

    private static Task<string> CalendarAsync(HttpClient claude) => claude.GetStringAsync($"{Path}?from={On(0)}&to={On(13)}");

    private static async Task<string> PublicAsync(Site site) => string.Join(" ", (await (await site.CreateClient().GetAsync($"/api/meetings/availability?from={On(0)}&to={On(6)}")).JsonAsync())
        .GetProperty("days").EnumerateArray().Select(d => d.GetProperty("status").GetString()));

    private static IEnumerable<string?> Hints(JsonElement answer) => answer.GetProperty("hints").EnumerateArray().Select(h => h.GetProperty("text").GetString());

    [Fact]
    public async Task The_booking_page_shows_it_at_once_and_the_answer_can_put_everything_back()
    {
        await using var site = new Site();
        var (claude, _, marc) = await TeamAsync(site);
        // One day had its own status, and Marc his own hours on another: both must come back, not only the usual week.
        await (await claude.PutAsJsonAsync(Path, new { from = On(1), status = "full" })).JsonAsync();
        await (await claude.PutAsJsonAsync(Path, new { from = On(2), hosts = new[] { new { id = marc.Id, mode = "there", from = "12:00", to = "15:00" } } })).JsonAsync();
        var before = await CalendarAsync(claude);
        Assert.Equal("open full open open open closed closed", await PublicAsync(site));

        var answer = await (await claude.PutAsJsonAsync(Path, new { from = On(0), to = On(6), weekdays = new[] { 1, 2, 3 }, status = "Closed", hosts = new[] { new { id = marc.Id, mode = "away" } } })).JsonAsync();
        Assert.Equal("closed closed closed open open closed closed", await PublicAsync(site));
        Assert.Equal((3, 3), (answer.GetProperty("changed").GetInt32(), answer.GetProperty("days").GetArrayLength()));

        foreach (var day in answer.GetProperty("days").EnumerateArray())
        {
            var was = day.GetProperty("before");
            await (await claude.PutAsJsonAsync(Path, new { from = day.GetProperty("date").GetString(), status = was.GetProperty("set").GetString(), hosts = was.GetProperty("hosts") })).JsonAsync();
        }
        Assert.Equal(before, await CalendarAsync(claude));
    }

    [Fact]
    public async Task The_preview_tells_the_same_and_changes_nothing()
    {
        await using var site = new Site();
        var (claude, _, marc) = await TeamAsync(site);
        var before = await CalendarAsync(claude);
        var ask = new { from = On(0), to = On(4), status = "full", hosts = new[] { new { id = marc.Id, mode = "there", from = "12:00", to = "15:00" } } };

        var preview = await (await claude.PostAsJsonAsync($"{Path}/preview", ask)).JsonAsync();
        Assert.Equal(before, await CalendarAsync(claude));
        Assert.Equal(preview.GetRawText(), (await (await claude.PutAsJsonAsync(Path, ask)).JsonAsync()).GetRawText());
        Assert.NotEqual(before, await CalendarAsync(claude));

        // Sent twice, nothing more happens.
        var once = await CalendarAsync(claude);
        Assert.Equal(0, (await (await claude.PutAsJsonAsync(Path, ask)).JsonAsync()).GetProperty("changed").GetInt32());
        Assert.Equal(once, await CalendarAsync(claude));
    }

    [Fact]
    public async Task It_can_say_who_could_take_each_free_time()
    {
        await using var site = new Site();
        var (claude, anna, marc) = await TeamAsync(site);
        await site.MeetingAsync("gil", "Gil Guest", On(0), MeetingStatuses.Booked, b => (b.Time, b.DurationMinutes, b.HostId) = ("10:00", 45, marc.Id));
        var day = $"from={On(0)}&to={On(0)}";
        async Task<JsonElement> Day(HttpClient who, string path) => (await (await who.GetAsync(path)).JsonAsync()).GetProperty("days")[0];

        var takers = (await Day(claude, $"{Path}?{day}&takers=true")).GetProperty("takers");
        IEnumerable<string?> Who(string slot) => takers.GetProperty(slot).GetProperty(MeetingKinds.Video).EnumerateArray().Select(id => id.GetString()).Order();
        Assert.Equal(new[] { anna.Id }, Who("10:00"));
        Assert.Equal(new[] { anna.Id, marc.Id }.Order(), Who("13:00"));

        // The same times and ways as on the page for guests, which never says who. The console did not ask, and gets no more than before.
        var free = (await Day(site.CreateClient(), $"/api/meetings/availability?{day}")).GetProperty("slotTypes").EnumerateObject();
        Assert.Equal(free.Select(slot => $"{slot.Name} {string.Join(" ", slot.Value.EnumerateArray())}"), takers.EnumerateObject().Select(slot => $"{slot.Name} {string.Join(" ", slot.Value.EnumerateObject().Select(way => way.Name))}"));
        Assert.False((await Day(claude, $"{Path}?{day}")).TryGetProperty("takers", out _));
    }

    [Fact]
    public async Task What_is_booked_stays_and_is_named()
    {
        await using var site = new Site();
        var (claude, _, marc) = await TeamAsync(site);
        await site.MeetingAsync("gil", "Gil Guest", On(1), MeetingStatuses.Booked, b => (b.HostId, b.HostName) = (marc.Id, "Marc Example"));
        await site.MeetingAsync("off", "Off Guest", On(1), MeetingStatuses.Declined, b => b.HostId = marc.Id);

        var answer = await (await claude.PutAsJsonAsync(Path, new { from = On(0), to = On(1), status = "closed", hosts = new[] { new { id = marc.Id, mode = "away" } } })).JsonAsync();
        Assert.Empty(answer.GetProperty("days")[0].GetProperty("meetings").EnumerateArray());
        var meeting = Assert.Single(answer.GetProperty("days")[1].GetProperty("meetings").EnumerateArray());
        Assert.Equal("gil Gil Guest confirmed Marc Example", string.Join(" ", new[] { "id", "name", "status", "host" }.Select(f => meeting.GetProperty(f).GetString())));
        Assert.Equal(new[] { "Marc Example still has meetings. Being away does not move them: give them to somebody else, or cancel them.", "What is already booked or asked for stays." }, Hints(answer));
        Assert.True((await site.Get<IMeetingStore>().GetBookingAsync("gil"))!.IsBooked());
    }

    [Fact]
    public async Task What_somebody_could_overlook_is_said()
    {
        await using var site = new Site();
        var (claude, anna, marc) = await TeamAsync(site);
        var lena = await site.AddAdminAsync("Lena");
        async Task<IEnumerable<string?>> Says(object ask) => Hints(await (await claude.PostAsJsonAsync($"{Path}/preview", ask)).JsonAsync());
        object Is(string id, string mode, string? from = null, string? to = null) => new { id, mode, from, to };

        Assert.Equal(new[] { "Nobody is in, so the booking page offers no time." }, await Says(new { from = On(0), hosts = new[] { Is(anna.Id, "away"), Is(marc.Id, "away") } }));
        // Saturday: open, but nobody's usual week has one.
        Assert.Equal(new[] { "Nobody is in, so the booking page offers no time." }, await Says(new { from = On(5), status = "open" }));
        Assert.Equal(new[] { "Marc Example's hours are outside the times on offer (10:00 to 18:00), so nobody can book them." }, await Says(new { from = On(0), hosts = new[] { Is(marc.Id, "there", "07:00", "09:00") } }));
        Assert.Equal(new[] { "Marc Example is in, but no time of the day fits their hours and the ways they meet, so nobody can book them." }, await Says(new { from = On(0), hosts = new[] { Is(marc.Id, "there", "10:10", "10:30") } }));
        Assert.Equal(new[] { "Lena Example is not switched on for meetings, so this has no effect yet." }, await Says(new { from = On(0), hosts = new[] { Is(lena.Id, "there", "10:00", "18:00") } }));
        Assert.Equal(new[] { "The day is closed, so nobody can ask for a time, whoever is in." }, await Says(new { from = On(5), hosts = new[] { Is(marc.Id, "there", "10:00", "18:00") } }));
        Assert.Contains("for now. This counts once the day is within reach.", Assert.Single(await Says(new { from = Invented.Day(120), status = "open", hosts = new[] { Is(marc.Id, "there", "10:00", "18:00") } })));
        Assert.Empty(await Says(new { from = On(0), hosts = new[] { Is(marc.Id, "away") } }));
    }

    [Fact]
    public async Task One_wrong_word_and_nothing_at_all_is_changed()
    {
        await using var site = new Site();
        var (claude, _, marc) = await TeamAsync(site);
        var before = await CalendarAsync(claude);
        var away = new { id = marc.Id, mode = "away" };
        foreach (var (ask, status, errorType) in new (object, int, string)[]
        {
            (new { from = On(0), status = "closed", hosts = new object[] { away, new { id = "nobody", mode = "away" } } }, 404, "not_found"),
            (new { from = On(0), status = "closed", hosts = new object[] { away, new { id = marc.Id, mode = "usual" } } }, 400, "invalid_host"),
            (new { from = On(0), status = "closed", hosts = new[] { new { id = marc.Id, mode = "sick" } } }, 400, "invalid_host"),
            (new { from = On(0), status = "closed", hosts = new[] { new { id = marc.Id, mode = "there" } } }, 400, "invalid_host"),
            (new { from = On(0), status = "holiday" }, 400, "invalid_status"),
            (new { from = On(0) }, 400, "invalid_status"),
            (new { from = On(0), to = On(62), status = "closed" }, 400, "invalid_range"),
            (new { from = On(1), to = On(0), status = "closed" }, 400, "invalid_range"),
            (new { status = "closed" }, 400, "invalid_range"),
            (new { from = Invented.Day(-1), to = On(0), status = "closed" }, 400, "past"),
            (new { from = On(0), to = On(1), weekdays = new[] { 6 }, status = "closed" }, 400, "invalid_weekdays"),
            (new { from = On(0), to = On(6), weekdays = new[] { 1, 8 }, status = "closed" }, 400, "invalid_weekdays"),
        })
        {
            await claude.PutAsJsonAsync(Path, ask).RefusedAsync(status, errorType);
            await claude.PostAsJsonAsync($"{Path}/preview", ask).RefusedAsync(status, errorType);
        }
        Assert.Equal(before, await CalendarAsync(claude));
    }

    [Fact]
    public async Task One_date_more_than_a_person_can_have_is_refused_and_none_is_dropped()
    {
        await using var site = new Site();
        var (claude, _, marc) = await TeamAsync(site);
        var full = Enumerable.Range(20, MeetingHost.MaxDays).Select(Invented.Day).ToList();
        await site.Get<IMeetingStore>().SaveHostAsync(new MeetingHost { Id = marc.Id, Days = full.Select(date => new MeetingHostDay { Date = date }).ToList() });

        await claude.PutAsJsonAsync(Path, new { from = On(0), hosts = new[] { new { id = marc.Id, mode = "away" } } }).RefusedAsync(400, "too_many_dates");
        Assert.Equal(full, (await site.Get<IMeetingStore>().ListHostsAsync()).Single(h => h.Id == marc.Id).Days.Select(d => d.Date));
    }

    [Fact]
    public async Task Changes_that_meet_all_stay()
    {
        await using var site = Invented.OnFiles(_folder);
        var (claude, _, marc) = await TeamAsync(site);
        var console = await site.SignInAsync(marc);
        var days = Enumerable.Range(0, 12).Select(On).ToList();

        var answers = await Task.WhenAll(days.Select(day => claude.PutAsJsonAsync(Path, new { from = day, hosts = new[] { new { id = marc.Id, mode = "away" } } }))
            .Append(console.PutAsJsonAsync($"/api/admin/meetings/hosts/{marc.Id}", new { meetingTypes = new[] { "phone" } })));
        foreach (var answer in answers) await answer.JsonAsync();

        var host = (await site.Get<IMeetingStore>().ListHostsAsync()).Single(h => h.Id == marc.Id);
        Assert.Equal(days, host.Days.Select(d => d.Date));
        Assert.Equal(new[] { "phone" }, host.MeetingTypes);
    }
}
