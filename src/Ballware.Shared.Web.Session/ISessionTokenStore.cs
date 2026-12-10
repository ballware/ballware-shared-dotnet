namespace Ballware.Shared.Web.Session;

/// <summary>
/// Persistiert <see cref="SessionTokens"/> pro Browser-Session (SID aus dem Session-Cookie).
/// Tokens gehören bewusst nicht in das <see cref="System.Security.Claims.ClaimsPrincipal"/>,
/// sondern in einen separaten, geschützten Store.
/// </summary>
public interface ISessionTokenStore
{
    Task SaveAsync(string sessionId, SessionTokens tokens, CancellationToken cancellationToken = default);

    Task<SessionTokens?> GetAsync(string sessionId, CancellationToken cancellationToken = default);
}