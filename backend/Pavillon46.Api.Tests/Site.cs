using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pavillon46.Api.Controllers;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>
/// The whole site in memory: its real pipeline, filters and stores, with invented people and a
/// clock that the tests move. Nothing here reaches Azure, SendGrid, Twilio or CadenceE.
/// </summary>
public sealed class Site : WebApplicationFactory<AssistantController>
{
    public const string Back = "https://hub.example.com/connect/back/pavillon";
    private const string Password = "Invented-Password-1";

    public string HubUrl { get; init; } = "https://hub.example.com";
    public bool Changes { get; init; } = true;
    public string TokenSecret { get; init; } = "a-long-secret-that-only-these-tests-use";
    public Action<IServiceCollection> Replace { get; init; } = _ => { };
    public TestClock Clock { get; } = new();

    static Site()
    {
        // The site loads the .env.local of the repository it starts in, and a developer's own keys
        // have no place in a test. So it starts elsewhere, with the appsettings.json of the build.
        Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_PAVILLON46_API", AppContext.BaseDirectory);
        Directory.SetCurrentDirectory(Path.GetTempPath());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<AzureStorageOptions>(o => o.ConnectionString = "");
            services.PostConfigure<ActivityOptions>(o => o.DisableFileStorage = true);
            services.PostConfigure<SendGridOptions>(o => o.ApiKey = "");
            services.PostConfigure<TwilioOptions>(o => o.AuthToken = "");
            services.PostConfigure<LeadsWebhookOptions>(o => o.ApiKey = "");
            services.PostConfigure<CadenceOptions>(o => o.OnboardingSecret = "");
            services.PostConfigure<AuthOptions>(o =>
            {
                o.DisableFileStorage = true;
                o.TokenSecret = TokenSecret;
            });
            services.PostConfigure<AssistantOptions>(o =>
            {
                o.HubUrl = HubUrl;
                o.Changes = Changes;
            });
            services.AddSingleton<TimeProvider>(Clock);
            Replace(services);
        });
    }

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    public async Task<Admin> AddAdminAsync(string firstName, bool mustChangePassword = false)
    {
        var admin = new Admin
        {
            Id = Guid.NewGuid().ToString("N"),
            Email = $"{firstName.ToLowerInvariant()}@example.com",
            FirstName = firstName,
            LastName = "Example",
            PasswordHash = PasswordHasher.Hash(Password),
            MustChangePassword = mustChangePassword,
        };
        await Get<IAdminStore>().UpsertAsync(admin);
        return admin;
    }

    /// <summary>Signs in as the console does, and returns a client with that session.</summary>
    public async Task<HttpClient> SignInAsync(Admin admin)
    {
        var said = await (await CreateClient().PostAsJsonAsync("/api/admin/auth/login", new { email = admin.Email, password = Password })).JsonAsync();
        return With(said.GetProperty("token").GetString()!);
    }

    public HttpClient With(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Presses "Allow". Returns the code from the address the browser is sent to.</summary>
    public static async Task<string> AllowAsync(HttpClient signedIn, string access = "read", string verifier = Verifier)
    {
        var said = await (await signedIn.PostAsJsonAsync("/api/assistant/allow", new { challenge = Challenge(verifier), access })).JsonAsync();
        var to = said.GetProperty("continueTo").GetString()!;
        Assert.StartsWith($"{Back}?code=", to);
        return QueryHelpers.ParseQuery(new Uri(to).Query)["code"].ToString();
    }

    public const string Verifier = "a-verifier-that-only-the-tests-know-1234567890";
    public static string Challenge(string verifier) => WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public Task<HttpResponseMessage> ConnectAsync(string code, string verifier = Verifier) =>
        CreateClient().PostAsJsonAsync("/api/assistant/connect", new { code, verifier });

    public Task<HttpResponseMessage> OpenAsync(string key, string access = "read") =>
        CreateClient().PostAsJsonAsync("/api/assistant/session", new { key, access });

    /// <summary>All the way: sign in, allow, connect.</summary>
    public async Task<string> KeyAsync(Admin admin, string access = "read")
    {
        var code = await AllowAsync(await SignInAsync(admin), access);
        return (await (await ConnectAsync(code)).JsonAsync()).GetProperty("key").GetString()!;
    }

    /// <summary>And a session: what Claude's side works with.</summary>
    public async Task<HttpClient> SessionAsync(string key, string access = "read") =>
        With((await (await OpenAsync(key, access)).JsonAsync()).GetProperty("token").GetString()!);
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Pass(TimeSpan time) => _now += time;
}

public static class Answers
{
    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage answer)
    {
        Assert.True(answer.IsSuccessStatusCode, $"{(int)answer.StatusCode} {await answer.Content.ReadAsStringAsync()}");
        return await answer.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>Refused with exactly this HTTP code and errorType, as the server that connects Claude expects.</summary>
    public static async Task RefusedAsync(this Task<HttpResponseMessage> asked, int status, string errorType)
    {
        var answer = await asked;
        var body = await answer.Content.ReadAsStringAsync();
        Assert.True((int)answer.StatusCode == status && body.Contains($"\"errorType\":\"{errorType}\""), $"expected {status} {errorType}, got {(int)answer.StatusCode} {body}");
    }
}
