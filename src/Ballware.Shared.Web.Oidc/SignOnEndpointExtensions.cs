using System.Diagnostics.CodeAnalysis;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ballware.Shared.Web.Oidc.Configuration;
using Ballware.Shared.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Ballware.Shared.Web.Oidc;

public static class SignOnEndpointExtensions
{
    internal const string SignOnLogCategory = "Ballware.Shared.Web.Oidc.SignOn";

    public static IEndpointRouteBuilder MapBallwareSignOnEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/signon/{accessToken}", HandleSignOnAsync)
            .ExcludeFromDescription();

        return app;
    }

    private static async Task<IResult> HandleSignOnAsync(
        HttpContext context,
        ISessionPrincipalProvider principalProvider,
        IOptions<BrowserAuthorizationOptions> options,
        ConfigurationManager<OpenIdConnectConfiguration> configurationManager,
        ILoggerFactory loggerFactory,
        string accessToken,
        string? redirect)
    {
        if (!IsSafeRedirect(redirect, context.Request, options.Value.SignOnAllowedHosts, options.Value.SignOnAllowedRedirectPathPrefixes))
        {
            return Results.BadRequest("Only redirects to allowed path prefixes on the request host or a configured sign-on host are allowed.");
        }

        var config = await configurationManager.GetConfigurationAsync();

        var handler = new JsonWebTokenHandler();
        var validationParameters = new TokenValidationParameters
        {
            ValidIssuer = options.Value.Issuer ?? options.Value.Authority,
            ValidAudience = options.Value.ClientId,
            IssuerSigningKeys = config.SigningKeys,
            ValidateLifetime = true,
        };

        if (!handler.CanReadToken(accessToken))
        {
            return Results.Unauthorized();
        }

        var jsonWebToken = handler.ReadJsonWebToken(accessToken);

        var result = await handler.ValidateTokenAsync(jsonWebToken, validationParameters);

        if (!result.IsValid)
        {
            return Results.Unauthorized();
        }

        var identity = new ClaimsIdentity(jsonWebToken.Claims, "Bearer");
        var principal = new ClaimsPrincipal(identity);

        var sessionId = await principalProvider.StorePrincipalAsync(context, principal);

        await ExchangeAndStoreTokensAsync(context.RequestServices, sessionId, accessToken, loggerFactory.CreateLogger(SignOnLogCategory));

        return Results.Redirect(redirect);
    }

    /// <summary>
    /// Optionales Token-Handling beim Signon: wenn ein <see cref="ISignOnTokenExchanger"/> registriert ist,
    /// wird das Access-Token exchanged und das Ergebnis über den <see cref="ISessionTokenStore"/> abgelegt.
    /// Fehler beim Exchange (oder fehlender Store) werden geloggt und brechen den Signon nicht ab —
    /// die Session läuft dann ohne delegierte Tokens weiter. Ohne registrierten Hook bleibt das
    /// bisherige Verhalten (nur Principal wird gespeichert).
    /// </summary>
    internal static async Task ExchangeAndStoreTokensAsync(IServiceProvider services, string sessionId, string accessToken, ILogger logger)
    {
        var exchanger = services.GetService<ISignOnTokenExchanger>();

        if (exchanger == null)
        {
            return;
        }

        try
        {
            var tokens = await exchanger.ExchangeAsync(accessToken);

            if (tokens == null)
            {
                return;
            }

            var tokenStore = services.GetService<ISessionTokenStore>();

            if (tokenStore != null)
            {
                await tokenStore.SaveAsync(sessionId, tokens);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Token exchange during sign-on failed; the session continues without delegated tokens.");
        }
    }

    internal static bool IsSafeRedirect([NotNullWhen(true)] string? redirect, HttpRequest request, string[] allowedHosts, string[] allowedRedirectPathPrefixes)
    {
        if (string.IsNullOrWhiteSpace(redirect))
        {
            return false;
        }

        // Kompatibilität zum Frontend: absolute http(s)-Redirect-URLs sind erlaubt, aber nur auf denselben
        // Host wie die Anfrage selbst oder auf einem per Authorization:SignOnAllowedHosts konfigurierten
        // Host (Reverse-Proxies liefern meist nicht den öffentlichen Host, z. B. nur "llm-app").
        // Open-Redirect auf nicht konfigurierte fremde Hosts bleibt geschlossen.
        // Achtung: Uri.TryCreate interpretiert "/chat" als absoluten file-URI — diese Fälle fallen
        // bewusst in den relativen Zweig zurück.
        if (Uri.TryCreate(redirect, UriKind.Absolute, out var absolute)
            && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            var requestHostMatch = string.Equals(absolute.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase);

            var allowedHostMatch = allowedHosts.Any(host => !string.IsNullOrWhiteSpace(host)
                && string.Equals(absolute.Host, TrimToHost(host), StringComparison.OrdinalIgnoreCase));

            if (!requestHostMatch && !allowedHostMatch)
            {
                return false;
            }

            // Für den konfigurierten öffentlichen Host gilt die Port-Regel nicht (der Proxy liefert keinen Port).
            if (requestHostMatch && !allowedHostMatch)
            {
                var isDefaultPort = absolute.Scheme == Uri.UriSchemeHttp ? absolute.Port == 80 : absolute.Port == 443;

                if (!isDefaultPort && request.Host.Port != absolute.Port)
                {
                    return false;
                }
            }

            return IsSafePath(absolute.AbsolutePath, allowedRedirectPathPrefixes);
        }

        if (!Uri.TryCreate(redirect, UriKind.Relative, out _))
        {
            return false;
        }

        return IsSafePath(redirect, allowedRedirectPathPrefixes);
    }

    internal static string TrimToHost(string value)
    {
        var host = value.Trim();

        var schemeIndex = host.IndexOf("://", StringComparison.Ordinal);

        if (schemeIndex >= 0)
        {
            host = host.Substring(schemeIndex + 3);
        }

        var end = host.IndexOfAny(['/', ':', '?', '#']);

        if (end >= 0)
        {
            host = host.Substring(0, end);
        }

        return host;
    }

    internal static bool IsSafePath(string rawPath, string[] allowedPrefixes)
    {
        // Percent-Dekodierung vor der Prüfung, damit kodierte Umwege (%2F, %2E) nicht durchrutschen.
        var decoded = Uri.UnescapeDataString(rawPath);

        var queryIndex = decoded.IndexOf('?');
        var path = queryIndex >= 0 ? decoded.Substring(0, queryIndex) : decoded;
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.StartsWith("/\\", StringComparison.Ordinal))
        {
            return false;
        }

        if (path.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        if (path == "/")
        {
            return true;
        }

        var pathString = new PathString(path);

        return Array.Exists(allowedPrefixes, prefix => pathString.StartsWithSegments(new PathString(prefix)));
    }
}
