using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>A sign-in notes its time on the account, and changes nothing else in it.</summary>
public sealed class SignInTests : IDisposable
{
    private const string Password = "Invented-Password-1";
    private readonly string _folder = Directory.CreateTempSubdirectory("pavillon46-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A store that lets a colleague act once: after the password was checked, before the sign-in is saved.</summary>
    public class Interrupted<T> : DispatchProxy where T : class
    {
        private T _store = null!;
        public Func<Task>? Colleague { get; set; }

        public static T Around(T store)
        {
            var proxy = Create<T, Interrupted<T>>();
            ((Interrupted<T>)(object)proxy)._store = store;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (Colleague is { } act && method!.Name is "NoteSignInAsync" or "UpsertAsync")
            {
                Colleague = null;
                act().GetAwaiter().GetResult();
            }
            return method!.Invoke(_store, args);
        }
    }

    // On files: the memory hands out the very record it keeps, so nothing could be lost there.
    private Site OnFiles() => new()
    {
        Replace = services =>
        {
            services.PostConfigure<AuthOptions>(o =>
            {
                o.DisableFileStorage = false;
                o.FilePath = Path.Combine(_folder, "members.jsonl");
            });
            services.AddSingleton(sp => Interrupted<IAdminStore>.Around(ActivatorUtilities.CreateInstance<AdminStore>(sp)));
            services.AddSingleton(sp => Interrupted<IMemberStore>.Around(ActivatorUtilities.CreateInstance<MemberStore>(sp)));
        },
    };

    private static async Task<HttpStatusCode> SignInAsync(Site site, string address, string email) =>
        (await site.CreateClient().PostAsJsonAsync(address, new { email, password = Password })).StatusCode;

    [Theory]
    [InlineData("suspended")]
    [InlineData("deleted")]
    [InlineData("new password")]
    public async Task What_a_colleague_does_to_an_administrator_meanwhile_stays(string what)
    {
        await using var site = OnFiles();
        var colleague = await site.SignInAsync(await site.AddAdminAsync("Anna"));
        var boris = await site.AddAdminAsync("Boris");
        var account = $"/api/admin/admins/{boris.Id}";
        ((Interrupted<IAdminStore>)site.Get<IAdminStore>()).Colleague = async () => await (what switch
        {
            "suspended" => await colleague.PutAsJsonAsync(account, new { status = "suspended" }),
            "deleted" => await colleague.DeleteAsync(account),
            _ => await colleague.PostAsync($"{account}/reset-password?sendEmail=false", null),
        }).JsonAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, await SignInAsync(site, "/api/admin/auth/login", boris.Email));
        Assert.NotEqual(HttpStatusCode.OK, await SignInAsync(site, "/api/admin/auth/login", boris.Email));
        Assert.Equal(what switch { "suspended" => "suspended", "deleted" => null, _ => "active" }, (await site.Get<IAdminStore>().GetByIdAsync(boris.Id))?.Status);
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("deleted")]
    [InlineData("new password")]
    public async Task What_a_colleague_does_to_a_member_meanwhile_stays(string what)
    {
        await using var site = OnFiles();
        var colleague = await site.SignInAsync(await site.AddAdminAsync("Anna"));
        var mia = await site.Get<IMemberStore>().UpsertAsync(new Member { Id = "mia", Email = "mia@example.com", FirstName = "Mia", LastName = "Example", PasswordHash = PasswordHasher.Hash(Password) });
        var account = $"/api/admin/members/{mia.Id}";
        ((Interrupted<IMemberStore>)site.Get<IMemberStore>()).Colleague = async () => await (what switch
        {
            "suspended" => await colleague.PutAsJsonAsync(account, new { status = "suspended" }),
            "deleted" => await colleague.DeleteAsync(account),
            _ => await colleague.PostAsync($"{account}/reset-password?sendEmail=false", null),
        }).JsonAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, await SignInAsync(site, "/api/auth/login", mia.Email));
        Assert.NotEqual(HttpStatusCode.OK, await SignInAsync(site, "/api/auth/login", mia.Email));
        Assert.Equal(what switch { "suspended" => "suspended", "deleted" => null, _ => "active" }, (await site.Get<IMemberStore>().GetByIdAsync(mia.Id))?.Status);
    }

    [Fact]
    public async Task The_time_of_the_sign_in_is_noted()
    {
        await using var site = OnFiles();
        var boris = await site.AddAdminAsync("Boris");
        var mia = await site.Get<IMemberStore>().UpsertAsync(new Member { Id = "mia", Email = "mia@example.com", PasswordHash = PasswordHasher.Hash(Password) });
        Assert.Equal(HttpStatusCode.OK, await SignInAsync(site, "/api/admin/auth/login", boris.Email));
        Assert.Equal(HttpStatusCode.OK, await SignInAsync(site, "/api/auth/login", mia.Email));
        Assert.False(string.IsNullOrEmpty((await site.Get<IAdminStore>().GetByIdAsync(boris.Id))!.LastLoginAt));
        Assert.False(string.IsNullOrEmpty((await site.Get<IMemberStore>().GetByIdAsync(mia.Id))!.LastLoginAt));
    }
}
