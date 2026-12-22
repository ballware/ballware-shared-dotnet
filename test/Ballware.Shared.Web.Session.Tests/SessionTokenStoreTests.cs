using System.Security.Cryptography;
using System.Text.Json;
using Ballware.Shared.Web.Session.Configuration;
using Ballware.Shared.Web.Session.Internal;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Ballware.Shared.Web.Session.Tests;

public class SessionTokenStoreTests
{
    private static MemoryDistributedCache CreateCache() =>
        new(Options.Create(new MemoryDistributedCacheOptions()));

    [Test]
    public async Task SaveAndGet_RoundTripsTokens()
    {
        var options = new WebSessionOptions
        {
            SessionCacheKeyPrefix = "test:session:",
            DataProtectionPurpose = "Test.Purpose"
        };

        var cache = CreateCache();
        var store = new SessionTokenStore(cache, new EphemeralDataProtectionProvider(), options);

        var tokens = new SessionTokens("access-token-1", "refresh-token-1");

        await store.SaveAsync("session-1", tokens);

        var loaded = await store.GetAsync("session-1");

        Assert.Multiple(() =>
        {
            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded!.AccessToken, Is.EqualTo("access-token-1"));
            Assert.That(loaded.RefreshToken, Is.EqualTo("refresh-token-1"));
        });
    }

    [Test]
    public async Task SaveAndGet_SupportsMissingRefreshToken()
    {
        var options = new WebSessionOptions();
        var store = new SessionTokenStore(CreateCache(), new EphemeralDataProtectionProvider(), options);

        await store.SaveAsync("session-1", new SessionTokens("access-token-1", null));

        var loaded = await store.GetAsync("session-1");

        Assert.Multiple(() =>
        {
            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded!.AccessToken, Is.EqualTo("access-token-1"));
            Assert.That(loaded.RefreshToken, Is.Null);
        });
    }

    [Test]
    public async Task GetAsync_ReturnsNullForUnknownSessionId()
    {
        var options = new WebSessionOptions();
        var store = new SessionTokenStore(CreateCache(), new EphemeralDataProtectionProvider(), options);

        var tokens = await store.GetAsync(Guid.NewGuid().ToString());

        Assert.That(tokens, Is.Null);
    }

    [Test]
    public async Task SaveAsync_WritesToPrefixedTokensCacheKey()
    {
        var options = new WebSessionOptions
        {
            SessionCacheKeyPrefix = "llm:session:"
        };

        var cache = CreateCache();
        var store = new SessionTokenStore(cache, new EphemeralDataProtectionProvider(), options);

        await store.SaveAsync("session-1", new SessionTokens("access-token-1", null));

        var stored = await cache.GetStringAsync("llm:session:tokens:session-1");

        Assert.That(stored, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public async Task Tokens_AreDataProtectedAndOnlyReadableWithConfiguredPurpose()
    {
        var options = new WebSessionOptions
        {
            DataProtectionPurpose = "Custom.Purpose"
        };

        var cache = CreateCache();
        var dataProtection = new EphemeralDataProtectionProvider();
        var store = new SessionTokenStore(cache, dataProtection, options);

        await store.SaveAsync("session-1", new SessionTokens("access-token-1", "refresh-token-1"));

        var serialized = (await cache.GetStringAsync($"{options.SessionCacheKeyPrefix}tokens:session-1"))!;
        var protectedBytes = Convert.FromBase64String(serialized);

        Assert.Multiple(() =>
        {
            // Der Rohtag ist nicht im Klartext lesbar.
            Assert.That(System.Text.Encoding.UTF8.GetString(protectedBytes), Does.Not.Contain("access-token-1"));

            // Nur mit dem konfigurierten Purpose entschlüsselbar.
            var unprotected = dataProtection.CreateProtector("Custom.Purpose").Unprotect(protectedBytes);
            var tokens = JsonSerializer.Deserialize<SessionTokens>(unprotected);

            Assert.That(tokens!.AccessToken, Is.EqualTo("access-token-1"));

            Assert.Throws< CryptographicException>(
                () => dataProtection.CreateProtector("Ballware.Web.Session.ClaimsPrincipal").Unprotect(protectedBytes));
        });
    }
}