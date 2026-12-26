using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>The record behind a connection, on both fallbacks. On Azure the row's ETag does the same work.</summary>
public sealed class AssistantConnectionStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pavillon46-tests-").FullName;
    private readonly MemberPrincipal _anna = new() { MemberId = "anna" };

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private AssistantConnectionStore Store(string kind, string secret = "a-long-secret-that-only-these-tests-use") => new(
        Options.Create(new AzureStorageOptions()),
        Options.Create(new AuthOptions { DisableFileStorage = kind == "memory", FilePath = Path.Combine(_folder, "members.jsonl"), TokenSecret = secret }),
        TimeProvider.System,
        NullLogger<AssistantConnectionStore>.Instance);

    [Theory]
    [InlineData("memory", 200)]
    [InlineData("file", 20)]
    public async Task A_code_sent_at_the_same_moment_works_once(string kind, int rounds)
    {
        var store = Store(kind);
        for (var round = 0; round < rounds; round++)
        {
            var code = await store.AllowAsync(_anna, "read", Site.Challenge(Site.Verifier));
            using var together = new Barrier(4);
            var made = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            {
                together.SignalAndWait();
                return store.ConnectAsync(code, Site.Verifier);
            })));
            Assert.Single(made, m => m is not null);
        }
    }

    [Theory]
    [InlineData("memory", 200)]
    [InlineData("file", 20)]
    public async Task Nothing_brings_back_a_connection_that_was_ended_at_the_same_moment(string kind, int rounds)
    {
        var store = Store(kind);
        for (var round = 0; round < rounds; round++)
        {
            var (connection, _) = (await store.ConnectAsync(await store.AllowAsync(_anna, "read", Site.Challenge(Site.Verifier)), Site.Verifier))!.Value;
            using var together = new Barrier(2);
            await Task.WhenAll(
                Task.Run(() => { together.SignalAndWait(); return store.EndAllAsync(_anna.MemberId); }),
                Task.Run(() => { together.SignalAndWait(); return store.MarkUsedAsync(connection.Id); }));
            Assert.False(await store.IsOpenAsync(connection.Id));
            Assert.False(await store.MarkUsedAsync(connection.Id));
        }
    }

    [Fact]
    public async Task Many_sessions_can_be_opened_at_the_same_moment()
    {
        var store = Store("file");
        var (connection, _) = (await store.ConnectAsync(await store.AllowAsync(_anna, "read", Site.Challenge(Site.Verifier)), Site.Verifier))!.Value;
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => store.MarkUsedAsync(connection.Id))), Assert.True);
        Assert.NotNull(Assert.Single(await store.ListOpenAsync(new Admin { Id = "anna" })).LastUsedAt);
    }

    [Fact]
    public async Task What_is_kept_holds_neither_the_code_nor_the_key()
    {
        var store = Store("file");
        var code = await store.AllowAsync(_anna, "read", Site.Challenge(Site.Verifier));
        var file = Path.Combine(_folder, "assistant_connections.jsonl");
        Assert.DoesNotContain(code, await File.ReadAllTextAsync(file));
        var (_, key) = (await store.ConnectAsync(code, Site.Verifier))!.Value;
        Assert.DoesNotContain(key, await File.ReadAllTextAsync(file));
        // A new start of the site knows the connection by its key all the same.
        Assert.NotNull(await Store("file").FindByKeyAsync(key));
        // With a new AUTH_TOKEN_SECRET it does not: that signs everyone out, Claude too.
        Assert.Null(await Store("file", "another-long-secret-that-only-these-tests-use").FindByKeyAsync(key));
    }
}
