using Microsoft.AspNetCore.HttpOverrides;
using System.Net;

namespace DevInstance.DevCoreApp.Server.Api.Core.Hosting;

/// <summary>
/// Honours <c>X-Forwarded-For</c> / <c>X-Forwarded-Proto</c> from a trusted TLS-terminating reverse
/// proxy (Caddy, nginx, a cloud load balancer). Without it, behind a proxy every request looks like
/// plain http from the proxy's IP: HTTPS redirection can loop, absolute links come out as
/// <c>http://</c>, and audit logs / login history record the proxy's address.
///
/// Only proxies listed under <c>ReverseProxy:KnownNetworks</c> / <c>ReverseProxy:KnownProxies</c>
/// (plus loopback, trusted by default) may set the headers. With nothing configured, forwarded
/// headers from remote callers are ignored, so direct hosting behaves as before. Do not use
/// <c>ASPNETCORE_FORWARDEDHEADERS_ENABLED=true</c> instead: it trusts every sender, letting any
/// client spoof its IP.
/// </summary>
public static class ReverseProxyHosting
{
    public const string KnownNetworksKey = "ReverseProxy:KnownNetworks";
    public const string KnownProxiesKey = "ReverseProxy:KnownProxies";

    public static IServiceCollection AddReverseProxySupport(this IServiceCollection services, IConfiguration configuration)
    {
        var networks = configuration.GetSection(KnownNetworksKey).Get<string[]>() ?? [];
        var proxies = configuration.GetSection(KnownProxiesKey).Get<string[]>() ?? [];

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;

            // KnownIPNetworks, not the obsolete (.NET 10) KnownNetworks.
            foreach (var network in networks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }

            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }
        });

        return services;
    }

    /// <summary>
    /// Must be the first middleware, before the exception handler, HSTS, HTTPS redirection and
    /// correlation-id/logging, so everything after it sees the client's scheme and IP.
    /// </summary>
    public static IApplicationBuilder UseReverseProxySupport(this IApplicationBuilder app)
        => app.UseForwardedHeaders();
}
