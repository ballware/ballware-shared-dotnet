using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Ballware.Shared.Web.Session;

public interface ISessionPrincipalProvider
{
    Task<ClaimsPrincipal?> GetPrincipalAsync(string sessionId);

    /// <summary>
    /// Persistiert den Principal und liefert die neu erzeugte Session-ID
    /// (gleichzeitig Wert des Session-Cookies), unter der auch zugehörige
    /// Tokens (z. B. über <see cref="ISessionTokenStore"/>) abgelegt werden können.
    /// </summary>
    Task<string> StorePrincipalAsync(HttpContext context, ClaimsPrincipal principal);
}
