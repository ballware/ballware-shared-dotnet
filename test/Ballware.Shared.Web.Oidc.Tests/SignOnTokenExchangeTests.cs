using Ballware.Shared.Web.Session;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ballware.Shared.Web.Oidc.Tests;

public class SignOnTokenExchangeTests
{
    private sealed class FakeExchanger(SessionTokens? result, Exception? error = null) : ISignOnTokenExchanger
    {
        public string? ReceivedAccessToken { get; private set; }

        public int CallCount { get; private set; }

        public Task<SessionTokens?> ExchangeAsync(string accessToken, CancellationToken cancellationToken = default)
        {
            CallCount++;
            ReceivedAccessToken = accessToken;

            return error != null
                ? Task.FromException<SessionTokens?>(error)
                : Task.FromResult(result);
        }
    }

    private sealed class FakeTokenStore : ISessionTokenStore
    {
        public List<(string SessionId, SessionTokens Tokens)> Saved { get; } = [];

        public Task SaveAsync(string sessionId, SessionTokens tokens, CancellationToken cancellationToken = default)
        {
            Saved.Add((sessionId, tokens));
            return Task.CompletedTask;
        }

        public Task<SessionTokens?> GetAsync(string sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<SessionTokens?>(null);
    }

    private static IServiceProvider BuildServices(Action<IServiceCollection> configure)
    {
        var collection = new ServiceCollection();

        configure(collection);

        return collection.BuildServiceProvider();
    }

    [Test]
    public async Task ExchangeAndStoreTokens_WithoutExchanger_DoesNothing()
    {
        var store = new FakeTokenStore();
        var services = BuildServices(s => s.AddSingleton<ISessionTokenStore>(store));

        Assert.DoesNotThrowAsync(async () =>
            await SignOnEndpointExtensions.ExchangeAndStoreTokensAsync(services, "session-1", "access-token-1", NullLogger.Instance));

        Assert.That(store.Saved, Is.Empty);
    }

    [Test]
    public async Task ExchangeAndStoreTokens_WithExchanger_StoresReturnedTokens()
    {
        var expected = new SessionTokens("exchanged-access", "exchanged-refresh");
        var exchanger = new FakeExchanger(expected);
        var store = new FakeTokenStore();
        var services = BuildServices(s =>
        {
            s.AddSingleton<ISignOnTokenExchanger>(exchanger);
            s.AddSingleton<ISessionTokenStore>(store);
        });

        await SignOnEndpointExtensions.ExchangeAndStoreTokensAsync(services, "session-1", "access-token-1", NullLogger.Instance);

        Assert.Multiple(() =>
        {
            Assert.That(exchanger.CallCount, Is.EqualTo(1));
            Assert.That(exchanger.ReceivedAccessToken, Is.EqualTo("access-token-1"));
            Assert.That(store.Saved, Has.Count.EqualTo(1));
            Assert.That(store.Saved[0].SessionId, Is.EqualTo("session-1"));
            Assert.That(store.Saved[0].Tokens, Is.SameAs(expected));
        });
    }

    [Test]
    public async Task ExchangeAndStoreTokens_WithNullResult_DoesNotStore()
    {
        var exchanger = new FakeExchanger(null);
        var store = new FakeTokenStore();
        var services = BuildServices(s =>
        {
            s.AddSingleton<ISignOnTokenExchanger>(exchanger);
            s.AddSingleton<ISessionTokenStore>(store);
        });

        await SignOnEndpointExtensions.ExchangeAndStoreTokensAsync(services, "session-1", "access-token-1", NullLogger.Instance);

        Assert.Multiple(() =>
        {
            Assert.That(exchanger.CallCount, Is.EqualTo(1));
            Assert.That(store.Saved, Is.Empty);
        });
    }

    [Test]
    public async Task ExchangeAndStoreTokens_WithExchangerError_DoesNotThrowAndDoesNotStore()
    {
        var exchanger = new FakeExchanger(null, new InvalidOperationException("exchange failed"));
        var store = new FakeTokenStore();
        var services = BuildServices(s =>
        {
            s.AddSingleton<ISignOnTokenExchanger>(exchanger);
            s.AddSingleton<ISessionTokenStore>(store);
        });

        Assert.DoesNotThrowAsync(async () =>
            await SignOnEndpointExtensions.ExchangeAndStoreTokensAsync(services, "session-1", "access-token-1", NullLogger.Instance));

        Assert.That(store.Saved, Is.Empty);
    }

    [Test]
    public async Task ExchangeAndStoreTokens_WithExchangerButWithoutStore_DoesNotThrow()
    {
        var exchanger = new FakeExchanger(new SessionTokens("exchanged-access", null));
        var services = BuildServices(s => s.AddSingleton<ISignOnTokenExchanger>(exchanger));

        Assert.DoesNotThrowAsync(async () =>
            await SignOnEndpointExtensions.ExchangeAndStoreTokensAsync(services, "session-1", "access-token-1", NullLogger.Instance));

        Assert.That(exchanger.CallCount, Is.EqualTo(1));
    }
}