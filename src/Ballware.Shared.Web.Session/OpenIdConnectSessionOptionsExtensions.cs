using Ballware.Shared.Web.Session.Configuration;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.DependencyInjection;

namespace Ballware.Shared.Web.Session;

public static class OpenIdConnectSessionOptionsExtensions
{
    public static void RegisterBallwareWebSessionTokenHandling(this OpenIdConnectOptions options)
    {
        options.SaveTokens = false;
        options.GetClaimsFromUserInfoEndpoint = false;

        options.Events = new OpenIdConnectEvents
        {
            OnTokenValidated = async context =>
            {
                var httpContext = context.HttpContext;
                var sessionOptions = httpContext.RequestServices.GetRequiredService<WebSessionOptions>();
                var sessionProvider = httpContext.RequestServices.GetRequiredService<ISessionPrincipalProvider>();

                var principal = context.Principal!;
                var sessionId = await sessionProvider.StorePrincipalAsync(httpContext, principal);

                var tokenEndpointResponse = context.TokenEndpointResponse;

                if (tokenEndpointResponse?.AccessToken != null)
                {
                    var tokenStore = httpContext.RequestServices.GetService<ISessionTokenStore>();

                    if (tokenStore != null)
                    {
                        await tokenStore.SaveAsync(sessionId, new SessionTokens(tokenEndpointResponse.AccessToken, tokenEndpointResponse.RefreshToken));
                    }
                }

                if (sessionOptions.SuppressDefaultSessionCookie)
                {
                    var returnUrl = context.Properties?.RedirectUri;

                    if (string.IsNullOrWhiteSpace(returnUrl) || !Uri.IsWellFormedUriString(returnUrl, UriKind.Relative))
                    {
                        returnUrl = "/";
                    }

                    context.HandleResponse();
                    httpContext.Response.Redirect(returnUrl!);
                }
            }
        };
    }
}
