using System.Text.Json;
using Ballware.Shared.Web.Session.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;

namespace Ballware.Shared.Web.Session.Internal;

class SessionTokenStore : ISessionTokenStore
{
    private IDistributedCache Cache { get; }
    private IDataProtectionProvider DataProtectionProvider { get; }
    private WebSessionOptions Options { get; }

    public SessionTokenStore(IDistributedCache cache, IDataProtectionProvider dataProtectionProvider, WebSessionOptions options)
    {
        Cache = cache;
        DataProtectionProvider = dataProtectionProvider;
        Options = options;
    }

    public async Task SaveAsync(string sessionId, SessionTokens tokens, CancellationToken cancellationToken = default)
    {
        var cacheOptions = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(Options.SessionCacheExpirationInMinutes)
        };

        var dataProtector = DataProtectionProvider.CreateProtector(Options.DataProtectionPurpose);

        var unprotectedBytes = JsonSerializer.SerializeToUtf8Bytes(tokens);
        var protectedBytes = dataProtector.Protect(unprotectedBytes);

        await Cache.SetStringAsync(CacheKey(sessionId), Convert.ToBase64String(protectedBytes), cacheOptions, cancellationToken);
    }

    public async Task<SessionTokens?> GetAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var serializedTokens = await Cache.GetStringAsync(CacheKey(sessionId), cancellationToken);

        if (string.IsNullOrEmpty(serializedTokens))
        {
            return null;
        }

        var dataProtector = DataProtectionProvider.CreateProtector(Options.DataProtectionPurpose);

        var unprotectedBytes = dataProtector.Unprotect(Convert.FromBase64String(serializedTokens));

        return JsonSerializer.Deserialize<SessionTokens>(unprotectedBytes);
    }

    private string CacheKey(string sessionId) => $"{Options.SessionCacheKeyPrefix}tokens:{sessionId}";
}