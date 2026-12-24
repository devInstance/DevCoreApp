using System.Net;
using System.Text;
using System.Text.Json;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Api.Core.OAuth;

/// <summary>
/// The anonymous protocol endpoints of the MCP endpoint's authorization server (RFC 6749, 7591,
/// 7009, 8414, 9728; docs/mcp-oauth-plan.md §4.3). Thin by design, like a controller: each reads
/// the request, makes one service call and writes the protocol's answer.
///
/// Not <c>ApiControllerBase</c>: OAuth errors are <c>{ "error", "error_description" }</c>, not
/// <c>WebServiceError</c>, and the token and revoke endpoints take form posts. Forms are read with
/// <c>ReadFormAsync</c> rather than bound, so the host's antiforgery check (which applies to bound
/// forms) does not refuse clients that have no antiforgery token to send.
/// </summary>
internal static class OAuthEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---------- Discovery ----------

    public static IResult AuthorizationServerMetadata(IOptions<OAuthServerSettings> options)
    {
        var issuer = options.Value.Issuer;
        return Results.Json(new Dictionary<string, object>
        {
            ["issuer"] = issuer,
            ["authorization_endpoint"] = issuer + OAuthPaths.Authorize,
            ["token_endpoint"] = issuer + OAuthPaths.Token,
            ["registration_endpoint"] = issuer + OAuthPaths.Register,
            ["revocation_endpoint"] = issuer + OAuthPaths.Revoke,
            ["response_types_supported"] = new[] { "code" },
            ["response_modes_supported"] = new[] { "query" },
            ["grant_types_supported"] = new[] { OAuthGrantTypes.AuthorizationCode, OAuthGrantTypes.RefreshToken },
            ["code_challenge_methods_supported"] = new[] { Pkce.MethodS256 },
            ["token_endpoint_auth_methods_supported"] = AuthMethods,
            ["revocation_endpoint_auth_methods_supported"] = AuthMethods,
            ["scopes_supported"] = new[] { OAuthScopes.Mcp },
            ["authorization_response_iss_parameter_supported"] = true,
        }, Json);
    }

    public static IResult ProtectedResourceMetadata(IOptions<OAuthServerSettings> options)
    {
        var settings = options.Value;
        return Results.Json(new Dictionary<string, object>
        {
            ["resource"] = settings.Resource,
            ["authorization_servers"] = new[] { settings.Issuer },
            ["scopes_supported"] = new[] { OAuthScopes.Mcp },
            ["bearer_methods_supported"] = new[] { "header" },
        }, Json);
    }

    private static readonly string[] AuthMethods =
        [OAuthClientAuthMethods.None, OAuthClientAuthMethods.ClientSecretPost, OAuthClientAuthMethods.ClientSecretBasic];

    // ---------- Registration ----------

    public static async Task<IResult> RegisterAsync(HttpContext context, IOAuthClientRegistrationService service)
    {
        OAuthClientRegistrationRequest? request;
        try
        {
            request = await JsonSerializer.DeserializeAsync<OAuthClientRegistrationRequest>(context.Request.Body, Json, context.RequestAborted);
        }
        catch (JsonException)
        {
            return Error(StatusCodes.Status400BadRequest, OAuthErrors.InvalidClientMetadata, "The body must be a JSON client metadata document.");
        }
        if (request == null)
        {
            return Error(StatusCodes.Status400BadRequest, OAuthErrors.InvalidClientMetadata, "The body must be a JSON client metadata document.");
        }

        return await Protocol(context, async () =>
            Results.Json(await service.RegisterAsync(request), Json, statusCode: StatusCodes.Status201Created));
    }

    // ---------- Authorization ----------

    public static async Task<IResult> AuthorizeAsync(HttpContext context, IOAuthAuthorizationService service,
        IOptions<OAuthServerSettings> options, IScopeManager logManager)
    {
        var query = context.Request.Query;
        var request = new OAuthAuthorizeRequest
        {
            ResponseType = query["response_type"],
            ClientId = query["client_id"],
            RedirectUri = query["redirect_uri"],
            State = query["state"],
            Scope = query["scope"],
            CodeChallenge = query["code_challenge"],
            CodeChallengeMethod = query["code_challenge_method"],
            Resource = query["resource"],
        };

        try
        {
            var requestId = await service.BeginAsync(request);
            return Results.Redirect($"{OAuthPaths.ConsentPage}?request={Uri.EscapeDataString(requestId)}");
        }
        catch (OAuthException ex) when (ex.RedirectUri != null)
        {
            return Results.Redirect(OAuthRedirectUris.AppendQuery(ex.RedirectUri,
                ("error", ex.Error), ("error_description", ex.Description), ("state", ex.State), ("iss", options.Value.Issuer)));
        }
        catch (OAuthException ex)
        {
            // The client or its redirect URI is not trusted: tell the user, never redirect.
            logManager.CreateLogger(typeof(OAuthEndpoints).Name).W($"OAuth authorization refused: {ex.Error} ({ex.Description})");
            return ErrorPage(ex.Description);
        }
    }

    // ---------- Token ----------

    public static async Task<IResult> TokenAsync(HttpContext context, IOAuthTokenService service)
    {
        if (!context.Request.HasFormContentType)
        {
            return Error(StatusCodes.Status400BadRequest, OAuthErrors.InvalidRequest, "The token request must be application/x-www-form-urlencoded.");
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        if (!TryReadClientCredentials(context.Request, form, out var clientId, out var clientSecret, out var credentialError))
        {
            return credentialError!;
        }

        var request = new OAuthTokenRequest
        {
            GrantType = form["grant_type"],
            Code = form["code"],
            RedirectUri = form["redirect_uri"],
            CodeVerifier = form["code_verifier"],
            RefreshToken = form["refresh_token"],
            Resource = form["resource"],
            Scope = form["scope"],
            ClientId = clientId,
            ClientSecret = clientSecret,
        };

        NoStore(context.Response);
        return await Protocol(context, async () => Results.Json(await service.ExchangeAsync(request), Json));
    }

    // ---------- Revocation ----------

    public static async Task<IResult> RevokeAsync(HttpContext context, IOAuthTokenService service)
    {
        if (!context.Request.HasFormContentType)
        {
            return Error(StatusCodes.Status400BadRequest, OAuthErrors.InvalidRequest, "The revocation request must be application/x-www-form-urlencoded.");
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        if (!TryReadClientCredentials(context.Request, form, out var clientId, out var clientSecret, out var credentialError))
        {
            return credentialError!;
        }

        // RFC 7009 §2.2: unknown or already invalid tokens still answer 200.
        return await Protocol(context, async () =>
        {
            await service.RevokeAsync(form["token"], clientId, clientSecret);
            return Results.Ok();
        });
    }

    // ---------- Helpers ----------

    public static IResult Error(int statusCode, string error, string description) =>
        Results.Json(new Dictionary<string, string> { ["error"] = error, ["error_description"] = description }, Json, statusCode: statusCode);

    private static async Task<IResult> Protocol(HttpContext context, Func<Task<IResult>> call)
    {
        try
        {
            return await call();
        }
        catch (OAuthException ex)
        {
            if (ex.StatusCode == StatusCodes.Status401Unauthorized && context.Request.Headers.Authorization.ToString().StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers.WWWAuthenticate = "Basic realm=\"oauth\"";
            }
            return Error(ex.StatusCode, ex.Error, ex.Description);
        }
    }

    /// <summary>
    /// Client credentials from the <c>Authorization: Basic</c> header (RFC 6749 §2.3.1: both parts
    /// form-encoded) or the form. Using both at once is refused.
    /// </summary>
    private static bool TryReadClientCredentials(HttpRequest request, IFormCollection form,
        out string? clientId, out string? clientSecret, out IResult? error)
    {
        clientId = form["client_id"];
        clientSecret = form["client_secret"];
        error = null;

        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(clientSecret))
        {
            error = Error(StatusCodes.Status400BadRequest, OAuthErrors.InvalidRequest, "Send client credentials in the Authorization header or the form, not both.");
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..].Trim()));
            var colon = decoded.IndexOf(':');
            if (colon < 0)
            {
                throw new FormatException();
            }
            var headerId = WebUtility.UrlDecode(decoded[..colon]);
            if (!string.IsNullOrEmpty(clientId) && clientId != headerId)
            {
                error = Error(StatusCodes.Status400BadRequest, OAuthErrors.InvalidRequest, "client_id in the form does not match the Authorization header.");
                return false;
            }
            clientId = headerId;
            clientSecret = WebUtility.UrlDecode(decoded[(colon + 1)..]);
            return true;
        }
        catch (FormatException)
        {
            request.HttpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"oauth\"";
            error = Error(StatusCodes.Status401Unauthorized, OAuthErrors.InvalidClient, "Malformed Basic credentials.");
            return false;
        }
    }

    private static void NoStore(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers.Pragma = "no-cache";
    }

    private static IResult ErrorPage(string description)
    {
        var html = $"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><title>Connection failed</title>
            <meta name="viewport" content="width=device-width, initial-scale=1"></head>
            <body style="font-family: system-ui, sans-serif; max-width: 36rem; margin: 4rem auto; padding: 0 1rem;">
            <h1 style="font-size: 1.4rem;">The application could not be connected</h1>
            <p>{WebUtility.HtmlEncode(description)}</p>
            <p>Close this window and try connecting again from the application.</p>
            </body></html>
            """;
        return Results.Content(html, "text/html; charset=utf-8", Encoding.UTF8, StatusCodes.Status400BadRequest);
    }
}
