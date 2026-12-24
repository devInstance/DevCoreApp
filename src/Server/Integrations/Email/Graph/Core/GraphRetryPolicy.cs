// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Graph.Models.ODataErrors;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Retries Graph calls that fail with throttling or a transient server fault.
/// <para>
/// Graph answers throttling with 429 and a <c>Retry-After</c> header. That header is authoritative:
/// backing off for less makes throttling worse, and Graph escalates from per-request throttling to
/// tenant-wide blocks under sustained pressure. So a supplied <c>Retry-After</c> always wins over
/// our own backoff curve.
/// </para>
/// <para>
/// This is the inner, short-lived retry. The outer one is <c>BackgroundTaskWorker</c>'s exponential
/// backoff, which re-runs the whole sync task — that is what handles a mailbox being throttled for
/// minutes rather than seconds, so this policy stays deliberately impatient.
/// </para>
/// </summary>
internal sealed class GraphRetryPolicy
{
    private readonly int maxAttempts;
    private readonly TimeSpan baseDelay;
    private readonly TimeSpan maxDelay;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;

    public GraphRetryPolicy(
        int maxAttempts = 4,
        TimeSpan? baseDelay = null,
        TimeSpan? maxDelay = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        this.maxAttempts = Math.Max(1, maxAttempts);
        this.baseDelay = baseDelay ?? TimeSpan.FromSeconds(1);
        this.maxDelay = maxDelay ?? TimeSpan.FromSeconds(30);

        // Injectable so tests exercise the retry decisions without actually waiting.
        this.delay = delay ?? ((d, ct) => Task.Delay(d, ct));
    }

    /// <param name="idempotent">
    /// False for an operation that must not run twice — sending mail. Only throttling is retried
    /// then, because a 429 means Graph refused the request without acting on it. A 5xx is ambiguous
    /// (the message may already be on its way), so it surfaces as
    /// <see cref="MailSendOutcomeUnknownException"/> instead of being repeated.
    /// </param>
    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken,
        bool idempotent = true)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation(cancellationToken).ConfigureAwait(false);
            }
            catch (ODataError error) when (!idempotent && IsServerFault(error))
            {
                throw new MailSendOutcomeUnknownException(
                    $"Microsoft Graph failed while sending ({Describe(error)}); the message may or may not have gone out.",
                    error);
            }
            catch (ODataError error) when (IsRetryable(error) && attempt < maxAttempts)
            {
                var wait = RetryAfter(error) ?? Backoff(attempt);
                await delay(wait, cancellationToken).ConfigureAwait(false);
            }
            catch (ODataError error) when (IsThrottle(error))
            {
                // Attempts exhausted while still being throttled. Surface it as a port exception
                // carrying the provider's own hint so the caller can reschedule sensibly rather
                // than guessing.
                throw new MailThrottledException(
                    "Microsoft Graph is throttling this mailbox.", RetryAfter(error), error);
            }
            catch (ODataError error) when (IsSyncStateExpired(error))
            {
                // Expected: delta links go stale. The provider turns this into
                // MailSyncPage.WatermarkExpired and falls back to a bounded timestamp window.
                throw new GraphSyncStateExpiredException(error);
            }
            catch (ODataError error) when (IsAuthFailure(error))
            {
                throw new MailAuthorizationRequiredException(
                    "Microsoft Graph rejected the credential; the mailbox must be reconnected.", error);
            }
            catch (ODataError error)
            {
                throw new MailProviderException(
                    $"Microsoft Graph request failed: {Describe(error)}", error);
            }
        }
    }

    public async Task ExecuteAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken,
        bool idempotent = true)
        => await ExecuteAsync<object?>(async ct =>
        {
            await operation(ct).ConfigureAwait(false);
            return null;
        }, cancellationToken, idempotent).ConfigureAwait(false);

    private TimeSpan Backoff(int attempt)
    {
        var scaled = baseDelay * Math.Pow(2, attempt - 1);
        return scaled > maxDelay ? maxDelay : scaled;
    }

    internal static bool IsThrottle(ODataError error) => error.ResponseStatusCode == 429;

    internal static bool IsAuthFailure(ODataError error)
        => error.ResponseStatusCode is 401 or 403;

    /// <summary>
    /// Graph answers a stale delta link with 410 Gone. The error code is also checked because 410
    /// is not exclusive to sync state.
    /// </summary>
    internal static bool IsSyncStateExpired(ODataError error)
        => error.ResponseStatusCode == 410
           || string.Equals(error.Error?.Code, "syncStateNotFound", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 429 and 5xx are worth retrying. 401/403/404 are not — the credential or the resource is the
    /// problem, and repeating the call only burns the caller's budget.
    /// </summary>
    internal static bool IsRetryable(ODataError error)
        => error.ResponseStatusCode == 429 || IsServerFault(error);

    internal static bool IsServerFault(ODataError error) => error.ResponseStatusCode >= 500;

    /// <summary>
    /// Reads <c>Retry-After</c>. Graph sends it as delta-seconds; an HTTP-date is legal per RFC
    /// 9110 so it is handled too, clamped to non-negative in case of clock skew.
    /// </summary>
    internal static TimeSpan? RetryAfter(ODataError error)
    {
        if (error.ResponseHeaders is null)
        {
            return null;
        }

        foreach (var name in new[] { "Retry-After", "retry-after" })
        {
            if (!error.ResponseHeaders.TryGetValue(name, out var values))
            {
                continue;
            }

            var raw = values.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            if (int.TryParse(raw, out var seconds))
            {
                return TimeSpan.FromSeconds(Math.Max(0, seconds));
            }

            if (DateTimeOffset.TryParse(raw, out var when))
            {
                var wait = when - DateTimeOffset.UtcNow;
                return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
            }
        }

        return null;
    }

    private static string Describe(ODataError error)
    {
        var code = error.Error?.Code;
        var message = error.Error?.Message ?? error.Message;
        return string.IsNullOrWhiteSpace(code) ? message : $"{code}: {message}";
    }
}
