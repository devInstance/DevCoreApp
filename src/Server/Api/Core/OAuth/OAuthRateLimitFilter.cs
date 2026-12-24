using System.Threading.RateLimiting;

namespace DevInstance.DevCoreApp.Server.Api.Core.OAuth;

/// <summary>
/// Per-address fixed-window limit on one anonymous OAuth endpoint. An endpoint filter rather than
/// the rate-limiting middleware, so the host pipeline needs no new <c>UseRateLimiter</c> call and the
/// limit exists only where OAuth is mapped. Over the limit: <c>429</c> with an OAuth error body.
///
/// The partition key is the connection's remote address. Behind a proxy that does not forward it,
/// every caller shares one window — the limit then caps the endpoint as a whole, which is still
/// what protects <c>OAuthClients</c> from unbounded growth.
/// </summary>
internal sealed class OAuthRateLimitFilter : IEndpointFilter, IDisposable
{
    private readonly PartitionedRateLimiter<HttpContext> limiter;

    public OAuthRateLimitFilter(int permitLimit, TimeSpan window)
    {
        limiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, permitLimit),
                    Window = window,
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        using var lease = limiter.AttemptAcquire(context.HttpContext);
        if (!lease.IsAcquired)
        {
            if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
            }
            return OAuthEndpoints.Error(StatusCodes.Status429TooManyRequests, "temporarily_unavailable", "Too many requests. Try again later.");
        }

        return await next(context);
    }

    public void Dispose() => limiter.Dispose();
}
