using System.Security.Claims;
using Ballware.Shared.Web.Session.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Ballware.Shared.Web.Session.Tests;

public class OpenIdConnectSessionOptionsExtensionsTests
{
    private sealed class FakeSessionPrincipalProvider : ISessionPrincipalProvider
    {
        public List<ClaimsPrincipal> Stored { get; } = [];

        public Task<ClaimsPrincipal?> GetPrincipalAsync(string sessionId) => Task.FromResult<ClaimsPrincipal?>(null);

        public Task<string> StorePrincipalAsync(HttpContext context, ClaimsPrincipal principal)
        {
            Stored.Add(principal);

            return Task.FromResult("session-1");
        }
    }

    private sealed class FakeSessionTokenStore : ISessionTokenStore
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

    private static TokenValidatedContext CreateContext(
        OpenIdConnectOptions options,
        FakeSessionPrincipalProvider principalProvider,
        FakeSessionTokenStore? tokenStore,
        OpenIdConnectMessage? tokenEndpointResponse)
    {
        var services = new ServiceCollection();
        var sessionOptions = new WebSessionOptions { SuppressDefaultSessionCookie = false };
        services.AddSingleton(sessionOptions);
        services.AddSingleton<ISessionPrincipalProvider>(principalProvider);

        if (tokenStore != null)
        {
            services.AddSingleton<ISessionTokenStore>(tokenStore);
        }

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };

        var scheme = new AuthenticationScheme(OpenIdConnectDefaults.AuthenticationScheme, "OpenID Connect", typeof(OpenIdConnectHandler));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "TestAuth"));
        var properties = new AuthenticationProperties { RedirectUri = "/chat/context-1" };

        return new TokenValidatedContext(httpContext, scheme, options, principal, properties)
        {
            TokenEndpointResponse = tokenEndpointResponse
        };
    }

    [Test]
    public async Task OnTokenValidated_StoresPrincipalAndTokensWhenTokenEndpointResponseIsPresent()
    {
        var options = new OpenIdConnectOptions { ClientId = "llm" };
        options.RegisterBallwareWebSessionTokenHandling();

        var principalProvider = new FakeSessionPrincipalProvider();
        var tokenStore = new FakeSessionTokenStore();

        var context = CreateContext(
            options,
            principalProvider,
            tokenStore,
            new OpenIdConnectMessage { AccessToken = "access-token-1", RefreshToken = "refresh-token-1" });

        await options.Events.OnTokenValidated(context);

        Assert.Multiple(() =>
        {
            Assert.That(principalProvider.Stored, Has.Count.EqualTo(1));
            Assert.That(tokenStore.Saved, Has.Count.EqualTo(1));
            Assert.That(tokenStore.Saved[0].SessionId, Is.EqualTo("session-1"));
            Assert.That(tokenStore.Saved[0].Tokens.AccessToken, Is.EqualTo("access-token-1"));
            Assert.That(tokenStore.Saved[0].Tokens.RefreshToken, Is.EqualTo("refresh-token-1"));
        });
    }

    [Test]
    public async Task OnTokenValidated_StoresTokensWithoutRefreshTokenWhenEndpointOmitsIt()
    {
        var options = new OpenIdConnectOptions { ClientId = "llm" };
        options.RegisterBallwareWebSessionTokenHandling();

        var tokenStore = new FakeSessionTokenStore();

        var context = CreateContext(
            options,
            new FakeSessionPrincipalProvider(),
            tokenStore,
            new OpenIdConnectMessage { AccessToken = "access-token-1" });

        await options.Events.OnTokenValidated(context);

        Assert.Multiple(() =>
        {
            Assert.That(tokenStore.Saved, Has.Count.EqualTo(1));
            Assert.That(tokenStore.Saved[0].Tokens.AccessToken, Is.EqualTo("access-token-1"));
            Assert.That(tokenStore.Saved[0].Tokens.RefreshToken, Is.Null);
        });
    }

    [Test]
    public async Task OnTokenValidated_WithoutTokenEndpointResponse_DoesNotStoreTokens()
    {
        var options = new OpenIdConnectOptions { ClientId = "llm" };
        options.RegisterBallwareWebSessionTokenHandling();

        var principalProvider = new FakeSessionPrincipalProvider();
        var tokenStore = new FakeSessionTokenStore();

        var context = CreateContext(options, principalProvider, tokenStore, null);

        await options.Events.OnTokenValidated(context);

        Assert.Multiple(() =>
        {
            Assert.That(principalProvider.Stored, Has.Count.EqualTo(1));
            Assert.That(tokenStore.Saved, Is.Empty);
        });
    }

    [Test]
    public async Task OnTokenValidated_WithoutTokenStore_StoresPrincipalAndDoesNotThrow()
    {
        var options = new OpenIdConnectOptions { ClientId = "llm" };
        options.RegisterBallwareWebSessionTokenHandling();

        var principalProvider = new FakeSessionPrincipalProvider();

        var context = CreateContext(
            options,
            principalProvider,
            null,
            new OpenIdConnectMessage { AccessToken = "access-token-1", RefreshToken = "refresh-token-1" });

        Assert.DoesNotThrowAsync(async () => await options.Events.OnTokenValidated(context));

        Assert.That(principalProvider.Stored, Has.Count.EqualTo(1));
    }
}