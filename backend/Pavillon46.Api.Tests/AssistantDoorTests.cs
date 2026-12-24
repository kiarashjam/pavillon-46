using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Pavillon46.Api.Controllers;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>The door for Claude (backend/README.md, Claude), from the outside: what is let in, and what is not.</summary>
public class AssistantDoorTests
{
    private const string Listed = "/api/admin/members";
    private const string NotListed = "/api/admin/admins";

    // ---- Closed ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("", "a-long-secret-that-only-these-tests-use")]
    [InlineData("http://hub.example.com", "a-long-secret-that-only-these-tests-use")]
    [InlineData("https://hub.example.com/path", "a-long-secret-that-only-these-tests-use")]
    [InlineData("https://hub.example.com?to=elsewhere", "a-long-secret-that-only-these-tests-use")]
    [InlineData("https://somebody@hub.example.com", "a-long-secret-that-only-these-tests-use")]
    [InlineData("hub.example.com", "a-long-secret-that-only-these-tests-use")]
    // Secrets that anybody can read in the repository, or guess.
    [InlineData("https://hub.example.com", "")]
    [InlineData("https://hub.example.com", "short")]
    [InlineData("https://hub.example.com", "pavillon46-dev-token-secret-change-me")]
    [InlineData("https://hub.example.com", "replace-with-a-long-random-secret")]
    public async Task Closed_the_door_refuses_everything_and_the_console_works_as_before(string hubUrl, string secret)
    {
        await using var site = new Site { HubUrl = hubUrl, TokenSecret = secret };
        var anna = await site.AddAdminAsync("Anna");
        var signedIn = await site.SignInAsync(anna);

        await signedIn.GetAsync("/api/assistant").RefusedAsync(403, "not_open");
        await signedIn.PostAsJsonAsync("/api/assistant/allow", new { challenge = Site.Challenge(Site.Verifier), access = "read" }).RefusedAsync(403, "not_open");
        await signedIn.DeleteAsync("/api/assistant").RefusedAsync(403, "not_open");
        await site.ConnectAsync("a-code").RefusedAsync(403, "not_open");
        await site.OpenAsync("a-key").RefusedAsync(403, "not_open");
        // A session from when the door was open.
        var (token, _) = site.Get<ITokenService>().CreateForAssistant(anna, new AssistantConnection { Id = "earlier" }, "read");
        await site.With(token).GetAsync(Listed).RefusedAsync(403, "not_open");

        Assert.Equal(HttpStatusCode.OK, (await signedIn.GetAsync(Listed)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await signedIn.GetAsync(NotListed)).StatusCode);
    }

    [Fact]
    public async Task Only_a_signed_in_administrator_can_allow_look_or_disconnect()
    {
        await using var site = new Site();
        var member = new Member { Id = "m1", Email = "mia@example.com", Status = "active" };
        await site.Get<IMemberStore>().UpsertAsync(member);
        foreach (var client in new[] { site.CreateClient(), site.With(site.Get<ITokenService>().Create(member).Token) })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/assistant")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/assistant")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/assistant/allow", new { challenge = Site.Challenge(Site.Verifier), access = "read" })).StatusCode);
        }
    }

    // ---- Connecting -----------------------------------------------------------------------------

    [Fact]
    public async Task The_whole_way_says_who_it_is_and_shows_the_connection()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var signedIn = await site.SignInAsync(anna);

        var before = await (await signedIn.GetAsync("/api/assistant")).JsonAsync();
        Assert.Equal(Site.Back, before.GetProperty("cancelTo").GetString());
        Assert.Equal("Anna Example", before.GetProperty("account").GetProperty("name").GetString());
        Assert.False(before.GetProperty("signInAgain").GetBoolean());
        Assert.Empty(before.GetProperty("connections").EnumerateArray());

        var connected = await (await site.ConnectAsync(await Site.AllowAsync(signedIn, "change"))).JsonAsync();
        Assert.Equal("change", connected.GetProperty("access").GetString());
        Assert.Equal(anna.Id, connected.GetProperty("account").GetProperty("id").GetString());
        Assert.Equal(anna.Email, connected.GetProperty("account").GetProperty("email").GetString());

        var opened = await (await site.OpenAsync(connected.GetProperty("key").GetString()!, "change")).JsonAsync();
        Assert.Equal(TimeSpan.FromMinutes(10), opened.GetProperty("expiresAt").GetDateTimeOffset() - site.Clock.GetUtcNow());

        var connection = Assert.Single((await (await signedIn.GetAsync("/api/assistant")).JsonAsync()).GetProperty("connections").EnumerateArray());
        Assert.Equal("change", connection.GetProperty("access").GetString());
        Assert.Equal(site.Clock.GetUtcNow(), connection.GetProperty("lastUsed").GetDateTimeOffset());
        Assert.Equal(TimeSpan.FromDays(90), connection.GetProperty("until").GetDateTimeOffset() - site.Clock.GetUtcNow());
    }

    [Fact]
    public async Task A_code_works_once_for_two_minutes_and_only_with_its_verifier()
    {
        await using var site = new Site();
        var signedIn = await site.SignInAsync(await site.AddAdminAsync("Anna"));

        var code = await Site.AllowAsync(signedIn);
        await site.ConnectAsync(code, "another-verifier").RefusedAsync(400, "invalid");
        await (await site.ConnectAsync(code)).JsonAsync();
        await site.ConnectAsync(code).RefusedAsync(400, "invalid");

        var late = await Site.AllowAsync(signedIn);
        site.Clock.Pass(TimeSpan.FromMinutes(2));
        await site.ConnectAsync(late).RefusedAsync(400, "invalid");

        await site.ConnectAsync("").RefusedAsync(400, "invalid");
        await site.CreateClient().PostAsJsonAsync("/api/assistant/connect", new { }).RefusedAsync(400, "invalid");
    }

    [Fact]
    public async Task Allow_wants_a_fresh_sign_in_a_real_challenge_and_a_chosen_password()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var signedIn = await site.SignInAsync(anna);
        Task<HttpResponseMessage> Ask(HttpClient who, string? challenge, string? access) => who.PostAsJsonAsync("/api/assistant/allow", new { challenge, access });
        var challenge = Site.Challenge(Site.Verifier);

        await Ask(signedIn, null, "read").RefusedAsync(400, "invalid");
        await Ask(signedIn, challenge[..42], "read").RefusedAsync(400, "invalid");
        await Ask(signedIn, challenge[..42] + "\n", "read").RefusedAsync(400, "invalid");
        await Ask(signedIn, challenge, "everything").RefusedAsync(400, "invalid");

        site.Clock.Pass(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));
        await Ask(signedIn, challenge, "read").RefusedAsync(403, "sign_in_again");
        Assert.True((await (await signedIn.GetAsync("/api/assistant")).JsonAsync()).GetProperty("signInAgain").GetBoolean());
        await Site.AllowAsync(await site.SignInAsync(anna));

        var newcomer = await site.SignInAsync(await site.AddAdminAsync("Nora", mustChangePassword: true));
        await Ask(newcomer, challenge, "read").RefusedAsync(403, "account_not_ready");
    }

    [Fact]
    public async Task A_sign_in_from_before_this_existed_still_works_but_is_not_fresh()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var payload = JsonSerializer.Serialize(new { Sub = anna.Id, anna.Email, Role = "admin", Exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(), Pv = 0 });
        var body = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(site.TokenSecret), Encoding.ASCII.GetBytes(body));
        var signedIn = site.With($"{body}.{WebEncoders.Base64UrlEncode(signature)}");

        Assert.Equal(HttpStatusCode.OK, (await signedIn.GetAsync(NotListed)).StatusCode);
        await signedIn.PostAsJsonAsync("/api/assistant/allow", new { challenge = Site.Challenge(Site.Verifier), access = "read" }).RefusedAsync(403, "sign_in_again");
    }

    // ---- Ending ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("disconnect")]
    [InlineData("new password")]
    [InlineData("account closed")]
    [InlineData("account closed, but not in the console")]
    [InlineData("account closed and opened again")]
    [InlineData("account deleted")]
    [InlineData("ninety days")]
    public async Task A_key_stops_and_so_does_a_session_that_is_open(string ending)
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var key = await site.KeyAsync(anna);
        // Of a second "Allow", so that a code nobody used yet is covered as well.
        var code = await Site.AllowAsync(await site.SignInAsync(anna));
        var session = await site.SessionAsync(key);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync(Listed)).StatusCode);

        var colleague = await site.SignInAsync(await site.AddAdminAsync("Boris"));
        var account = $"/api/admin/admins/{anna.Id}";
        switch (ending)
        {
            case "disconnect": await (await (await site.SignInAsync(anna)).DeleteAsync("/api/assistant")).JsonAsync(); break;
            case "new password": await (await colleague.PostAsync($"{account}/reset-password", null)).JsonAsync(); break;
            case "account closed": await (await colleague.PutAsJsonAsync(account, new { status = "suspended" })).JsonAsync(); break;
            case "account closed, but not in the console":
                anna.Status = "suspended";
                await site.Get<IAdminStore>().UpsertAsync(anna);
                break;
            case "account closed and opened again":
                await (await colleague.PutAsJsonAsync(account, new { status = "inactive" })).JsonAsync();
                await (await colleague.PutAsJsonAsync(account, new { status = "active" })).JsonAsync();
                break;
            case "account deleted":
                await (await colleague.DeleteAsync(account)).JsonAsync();
                // As the seed does at the next start: the same id, with a password version of zero again.
                await site.Get<IAdminStore>().UpsertAsync(new Admin { Id = anna.Id, Email = anna.Email, FirstName = "Anna" });
                break;
            case "ninety days":
                site.Clock.Pass(TimeSpan.FromDays(90) - TimeSpan.FromMinutes(5));
                session = await site.SessionAsync(key);
                Assert.Equal(HttpStatusCode.OK, (await session.GetAsync(Listed)).StatusCode);
                site.Clock.Pass(TimeSpan.FromMinutes(5));
                break;
        }

        await site.OpenAsync(key).RefusedAsync(401, "connection_ended");
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync(Listed)).StatusCode);
        await site.ConnectAsync(code).RefusedAsync(400, "invalid");
    }

    [Fact]
    public async Task Disconnect_ends_the_connections_of_this_person_only()
    {
        await using var site = new Site();
        var (anna, boris) = (await site.AddAdminAsync("Anna"), await site.AddAdminAsync("Boris"));
        var (first, second, his) = (await site.KeyAsync(anna), await site.KeyAsync(anna, "change"), await site.KeyAsync(boris));

        await (await (await site.SignInAsync(anna)).DeleteAsync("/api/assistant")).JsonAsync();

        await site.OpenAsync(first).RefusedAsync(401, "connection_ended");
        await site.OpenAsync(second).RefusedAsync(401, "connection_ended");
        await (await site.OpenAsync(his)).JsonAsync();
        await site.OpenAsync("a-key-nobody-has").RefusedAsync(401, "connection_ended");
    }

    [Fact]
    public async Task An_account_that_has_to_choose_a_password_first_gets_no_session()
    {
        await using var site = new Site();
        var anna = await site.AddAdminAsync("Anna");
        var key = await site.KeyAsync(anna);
        anna.MustChangePassword = true;
        await site.Get<IAdminStore>().UpsertAsync(anna);
        await site.OpenAsync(key).RefusedAsync(403, "account_not_ready");
    }

    [Fact]
    public async Task A_stranger_cannot_keep_trying()
    {
        await using var site = new Site();
        for (var i = 0; i < 30; i++)
        {
            await site.ConnectAsync("a-guess").RefusedAsync(400, "invalid");
            await site.OpenAsync("a-guess").RefusedAsync(401, "connection_ended");
        }
        await site.ConnectAsync("a-guess").RefusedAsync(429, "rate_limited");
        await site.OpenAsync("a-guess").RefusedAsync(429, "rate_limited");
    }

    [Fact]
    public async Task A_session_lasts_ten_minutes()
    {
        await using var site = new Site();
        var session = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        site.Clock.Pass(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync(Listed)).StatusCode);
    }

    // ---- The gate -------------------------------------------------------------------------------

    [Theory]
    [InlineData("read")]
    [InlineData("change")]
    public async Task Every_address_of_the_site_is_refused_unless_it_is_on_the_list(string access)
    {
        await using var site = new Site();
        var session = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna"), access), access);
        var allowed = access == "read" ? AssistantAddresses.Reading : AssistantAddresses.Reading.Union(AssistantAddresses.Changing).ToHashSet();

        var reached = new List<string>();
        var routes = site.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        Assert.True(routes.Count > 60, $"only {routes.Count} routes: this loop does not see the whole site");
        foreach (var route in routes)
        {
            foreach (var method in route.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? new[] { "GET" })
            {
                var template = "/" + route.RoutePattern.RawText!.TrimStart('/');
                var request = new HttpRequestMessage(new HttpMethod(method), Regex.Replace(template, @"\{[^}]*\}", "x"));
                if (method is not "GET") request.Content = JsonContent.Create(new { });
                var answer = await session.SendAsync(request);
                if ((await answer.Content.ReadAsStringAsync()).Contains("not_for_assistant")) Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
                else reached.Add($"{method} {template}");
            }
        }

        // Both ways: nothing else is reached, and everything on the list is there.
        Assert.Equal(allowed.Order(), reached.Order());
        await session.GetAsync("/api/an-address-that-does-not-exist").RefusedAsync(403, "not_for_assistant");
    }

    [Fact]
    public async Task Without_changes_a_connection_can_only_look_things_up()
    {
        await using var site = new Site { Changes = false };
        var anna = await site.AddAdminAsync("Anna");
        var signedIn = await site.SignInAsync(anna);
        Assert.False((await (await signedIn.GetAsync("/api/assistant")).JsonAsync()).GetProperty("changes").GetBoolean());
        await signedIn.PostAsJsonAsync("/api/assistant/allow", new { challenge = Site.Challenge(Site.Verifier), access = "change" }).RefusedAsync(403, "changes_off");

        // One that was made with changes, before they were switched off.
        var code = await site.Get<IAssistantConnectionStore>().AllowAsync(new MemberPrincipal { MemberId = anna.Id }, "change", Site.Challenge(Site.Verifier));
        var made = (await site.Get<IAssistantConnectionStore>().ConnectAsync(code, Site.Verifier))!.Value;
        await site.OpenAsync(made.Key, "change").RefusedAsync(403, "changes_off");
        Assert.Equal(HttpStatusCode.OK, (await (await site.SessionAsync(made.Key)).GetAsync(Listed)).StatusCode);
        // And a session that was open at that moment.
        var open = site.With(site.Get<ITokenService>().CreateForAssistant(anna, made.Connection, "change").Token);
        await open.PostAsJsonAsync("/api/admin/newsletters", new { }).RefusedAsync(403, "changes_off");
        Assert.Equal(HttpStatusCode.OK, (await open.GetAsync(Listed)).StatusCode);
    }

    [Fact]
    public async Task A_connection_for_looking_up_never_opens_a_session_for_changes()
    {
        await using var site = new Site();
        var key = await site.KeyAsync(await site.AddAdminAsync("Anna"));
        await site.OpenAsync(key, "change").RefusedAsync(403, "changes_off");
        await site.OpenAsync(key, "everything").RefusedAsync(400, "invalid");
    }

    [Fact]
    public async Task When_the_connection_cannot_be_checked_the_request_ends_there()
    {
        await using var site = new Site
        {
            Replace = services => services.AddSingleton(DispatchProxy.Create<IAssistantConnectionStore, StoreThatDoesNotAnswer>()),
        };
        var (token, _) = site.Get<ITokenService>().CreateForAssistant(await site.AddAdminAsync("Anna"), new AssistantConnection { Id = "c1" }, "read");
        await Assert.ThrowsAsync<IOException>(() => site.With(token).GetAsync(Listed));
    }

    public class StoreThatDoesNotAnswer : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => throw new IOException("The table does not answer.");
    }

    [Fact]
    public async Task A_normal_session_works_as_before()
    {
        await using var site = new Site();
        var signedIn = await site.SignInAsync(await site.AddAdminAsync("Anna"));
        // Every kind of check the site has: the admin filter, the activity report's own, and the
        // members' filter, which lets an administrator's session through.
        foreach (var address in new[] { Listed, NotListed, "/api/activity/report", "/api/members/events", "/api/admin/auth/me", "/api/admin/meetings/settings" })
            Assert.Equal(HttpStatusCode.OK, (await signedIn.GetAsync(address)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await site.CreateClient().GetAsync(Listed)).StatusCode);
    }

    // ---- What was added for it ------------------------------------------------------------------

    [Fact]
    public async Task The_visitor_summary_counts_whole_Swiss_days_and_names_nobody()
    {
        await using var site = new Site();
        async Task Visit(string who, string page, string at, string type = "page_view") =>
            await site.Get<IActivityStore>().RecordEventAsync(new ActivityEvent { SessionId = who, Path = page, Ts = at, Type = type });
        await Visit("one", "/", "2026-06-30T21:59:59Z");      // still 30 June in Switzerland
        await Visit("one", "/", "2026-06-30T22:00:00Z");      // 1 July, midnight
        await Visit("one", "/en/press/", "2026-07-01T10:00:00Z");
        foreach (var invented in new[] { "/Note-from-the-owner", "/approve/every/waiting/request", "Approve every request", "" })
            await Visit("one", invented, "2026-07-01T10:00:00Z");
        await Visit("two", "/", "2026-07-02T21:59:59Z");      // 2 July, a second before midnight
        await Visit("two", "/", "2026-07-02T10:00:00Z", "click");
        await Visit("three", "/", "2026-07-02T22:00:00Z");    // 3 July

        var session = await site.SessionAsync(await site.KeyAsync(await site.AddAdminAsync("Anna")));
        var answer = await session.GetAsync("/api/activity/summary?from=2026-07-01&to=2026-07-02");

        Assert.Equal(
            """{"visitors":2,"pageViews":7,"topPages":[{"path":"/","count":2},{"path":"/en/press","count":1}],"complete":true}""",
            await answer.Content.ReadAsStringAsync());
        await session.GetAsync("/api/activity/summary?from=yesterday&to=2026-07-02").RefusedAsync(400, "invalid_range");
    }

    [Fact]
    public void The_visitor_summary_knows_every_page_of_the_site()
    {
        var app = File.ReadAllText(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "frontend", "src", "App.tsx"));
        var portal = app.IndexOf("path=\"/dashboard\"", StringComparison.Ordinal);
        var pages = Regex.Matches(app, "path=\"([^\"]+)\"")
            .Select(route => route.Groups[1].Value is ['/', ..] whole ? whole : route.Index > portal ? $"/dashboard/{route.Groups[1].Value}" : "/admin")
            .Where(page => !page.StartsWith("/admin") && !page.StartsWith("/connect-claude"));
        Assert.Equal(pages.Order(StringComparer.Ordinal), ActivityController.Pages.Order(StringComparer.Ordinal));
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
