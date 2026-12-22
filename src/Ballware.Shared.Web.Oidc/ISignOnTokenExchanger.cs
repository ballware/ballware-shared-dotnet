using Ballware.Shared.Web.Session;

namespace Ballware.Shared.Web.Oidc;

/// <summary>
/// Optionaler Hook für den Signon-Endpunkt: exchanged das übergebene Access-Token
/// (z. B. per RFC-8693) und liefert die zugehörigen Session-Tokens zurück.
/// Die Speicherung übernimmt der Endpunkt über <see cref="ISessionTokenStore"/>.
/// Fehler muss die Implementierung nicht abfangen — der Signon bricht bei einer
/// Exception beim Exchange nicht ab (das Token-Handling ist optional).
/// </summary>
public interface ISignOnTokenExchanger
{
    Task<SessionTokens?> ExchangeAsync(string accessToken, CancellationToken cancellationToken = default);
}