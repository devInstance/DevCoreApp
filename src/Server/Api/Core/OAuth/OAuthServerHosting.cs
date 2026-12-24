using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;
using Microsoft.AspNetCore.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Api.Core.OAuth;

/// <summary>
/// Wiring of the MCP endpoint's OAuth authorization server (<c>Mcp:OAuth</c>, docs/mcp-oauth-plan.md).
/// Called by <see cref="McpServiceCollectionExtensions"/> — the host does not call it — and only
/// when <c>Mcp:Enabled</c> is true: OAuth exists only to open the MCP endpoint.
/// </summary>
public static class OAuthServerHosting
{
    /// <summary>
    /// Binds <c>Mcp:OAuth</c> (always, so the services resolve) and, when enabled, checks the issuer,
    /// registers the CORS policy and adds OAuth access tokens to the MCP endpoint: one more
    /// <see cref="IMcpBearerTokenScheme"/>, which also becomes the endpoint's challenge scheme.
    /// Returns whether OAuth is enabled.
    /// </summary>
    internal static bool AddCoreMcpOAuth(this IServiceCollection services, IConfiguration configuration, McpSettings mcp)
    {
        var section = configuration.GetSection(OAuthServerSettings.SectionName);
        var settings = section.Get<OAuthServerSettings>() ?? new OAuthServerSettings();
        var issuer = NormalizeIssuer(settings.Issuer, settings.Enabled);

        services.Configure<OAuthServerSettings>(section);
        services.PostConfigure<OAuthServerSettings>(options =>
        {
            options.Issuer = issuer;
            options.Resource = issuer + mcp.Path;
        });

        if (!settings.Enabled)
        {
            return false;
        }

        services.AddCors(options => options.AddPolicy(OAuthPaths.CorsPolicy, policy => policy
            .AllowAnyOrigin()
            .AllowAnyHeader()
            .WithMethods("GET", "POST", "DELETE")
            // Browser clients must read these to discover the authorization server and keep a session.
            .WithExposedHeaders("WWW-Authenticate", "Mcp-Session-Id", "Mcp-Protocol-Version")));

        services.AddMcpBearerTokenScheme<OAuthAccessTokenBearerScheme>();
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, OAuthAccessTokenAuthenticationHandler>(McpAuthenticationSchemes.OAuthAccessToken, null);
        services.Configure<McpEndpointAuthenticationOptions>(options => options.ChallengeScheme = McpAuthenticationSchemes.OAuthAccessToken);

        services.AddHostedService<OAuthMaintenanceHostedService>();
        return true;
    }

    /// <summary>
    /// Maps the discovery documents and the protocol endpoints, and opens the MCP endpoint itself to
    /// browser clients (CORS). Does nothing while OAuth is disabled.
    /// </summary>
    internal static void MapCoreMcpOAuth(this IEndpointRouteBuilder endpoints, McpSettings mcp, IEndpointConventionBuilder mcpEndpoint)
    {
        var settings = endpoints.ServiceProvider.GetRequiredService<IOptions<OAuthServerSettings>>().Value;
        if (!settings.Enabled)
        {
            return;
        }

        mcpEndpoint.RequireCors(OAuthPaths.CorsPolicy);

        var registrations = new OAuthRateLimitFilter(settings.RegistrationsPerHour, TimeSpan.FromHours(1));
        var requests = new OAuthRateLimitFilter(settings.RequestsPerMinute, TimeSpan.FromMinutes(1));

        var group = endpoints.MapGroup("")
            .AllowAnonymous()
            .RequireCors(OAuthPaths.CorsPolicy)
            .ExcludeFromDescription();

        group.MapGet(OAuthPaths.AuthorizationServerMetadata, OAuthEndpoints.AuthorizationServerMetadata);
        // RFC 9728 §3.1: the resource's path appended to the well-known root. The bare root is served
        // too, for clients that look there first; this server protects a single resource.
        group.MapGet(OAuthPaths.ProtectedResourceMetadata + mcp.Path, OAuthEndpoints.ProtectedResourceMetadata);
        group.MapGet(OAuthPaths.ProtectedResourceMetadata, OAuthEndpoints.ProtectedResourceMetadata);

        group.MapPost(OAuthPaths.Register, OAuthEndpoints.RegisterAsync).AddEndpointFilter(registrations);
        group.MapGet(OAuthPaths.Authorize, OAuthEndpoints.AuthorizeAsync).AddEndpointFilter(requests);
        group.MapPost(OAuthPaths.Token, OAuthEndpoints.TokenAsync).AddEndpointFilter(requests);
        group.MapPost(OAuthPaths.Revoke, OAuthEndpoints.RevokeAsync).AddEndpointFilter(requests);

        // The consent page is the Desktop client's index.html like every other client route, but it
        // must not be frameable: a page that frames it could trick a click on Approve. Its own
        // fallback (a literal route, so it wins over the client catch-all) adds the headers first.
        endpoints.MapFallbackToFile(OAuthPaths.ConsentPage, "index.html")
            .Add(builder =>
            {
                var serve = builder.RequestDelegate!;
                builder.RequestDelegate = context =>
                {
                    context.Response.Headers.XFrameOptions = "DENY";
                    context.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'none'";
                    context.Response.Headers.CacheControl = "no-store";
                    return serve(context);
                };
            });

        endpoints.ServiceProvider.GetRequiredService<IScopeManager>()
            .CreateLogger(typeof(OAuthServerHosting).Name)
            .I($"MCP OAuth authorization server mapped; issuer {settings.Issuer}, resource {settings.Resource}.");
    }

    /// <summary>
    /// The issuer must be an absolute origin — scheme, host, optional port, nothing else — because the
    /// metadata path is fixed at the root (RFC 8414 §3 inserts a path issuer's path after the
    /// well-known segment, which this server does not serve). <c>https</c>, or <c>http</c> on loopback
    /// for local development.
    /// </summary>
    internal static string NormalizeIssuer(string? issuer, bool required)
    {
        if (string.IsNullOrWhiteSpace(issuer))
        {
            if (required)
            {
                throw new InvalidOperationException(
                    $"{OAuthServerSettings.SectionName}:Issuer is required when OAuth is enabled: the public origin clients reach this host at, such as \"https://app.example.com\".");
            }
            return string.Empty;
        }

        if (!Uri.TryCreate(issuer.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && IsLocalHost(uri)))
            || uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException(
                $"{OAuthServerSettings.SectionName}:Issuer must be an https origin with no path, such as \"https://app.example.com\" (http is allowed only for localhost); got \"{issuer}\".");
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }

    // RFC 6761: *.localhost always resolves to loopback (the dev host is threadiq.dev.localhost).
    private static bool IsLocalHost(Uri uri) =>
        uri.IsLoopback || uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
}
