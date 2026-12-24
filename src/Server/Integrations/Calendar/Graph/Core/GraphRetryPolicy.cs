// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Graph.Models.ODataErrors;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// Retries Graph calendar calls that fail with throttling or a transient server fault, mirroring the
/// mail adapter's policy. Honours Graph's authoritative <c>Retry-After</c> and translates terminal
/// faults into the calendar port's own exception types.
/// <para>
/// This is the inner, short-lived retry. The outer one is <c>BackgroundTaskWorker</c>'s exponential
/// backoff, which re-runs the whole sync task.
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
        this.delay = delay ?? ((d, ct) => Task.Delay(d, ct));
    }

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation(cancellationToken).ConfigureAwait(false);
            }
            catch (ODataError error) when (IsRetryable(error) && attempt < maxAttempts)
            {
                var wait = RetryAfter(error) ?? Backoff(attempt);
                await delay(wait, cancellationToken).ConfigureAwait(false);
            }
            catch (ODataError error) when (IsThrottle(error))
            {
                throw new CalendarThrottledException(
                    "Microsoft Graph is throttling this calendar.", RetryAfter(error), error);
            }
            catch (ODataError error) when (IsSyncStateExpired(error))
            {
                throw new GraphCalendarSyncStateExpiredException(error);
            }
            catch (ODataError error) when (IsAuthFailure(error))
            {
                throw new CalendarAuthorizationRequiredException(
                    "Microsoft Graph rejected the credential; the mailbox must be reconnected " +
                    "(the Calendars.Read scope may not have been granted).", error);
            }
            catch (ODataError error)
            {
                throw new CalendarProviderException(
                    $"Microsoft Graph request failed: {Describe(error)}", error);
            }
        }
    }

    public async Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken)
        => await ExecuteAsync<object?>(async ct =>
        {
            await operation(ct).ConfigureAwait(false);
            return null;
        }, cancellationToken).ConfigureAwait(false);

    private TimeSpan Backoff(int attempt)
    {
        var scaled = baseDelay * Math.Pow(2, attempt - 1);
        return scaled > maxDelay ? maxDelay : scaled;
    }

    internal static bool IsThrottle(ODataError error) => error.ResponseStatusCode == 429;

    internal static bool IsAuthFailure(ODataError error) => error.ResponseStatusCode is 401 or 403;

    internal static bool IsSyncStateExpired(ODataError error)
        => error.ResponseStatusCode == 410
           || string.Equals(error.Error?.Code, "syncStateNotFound", StringComparison.OrdinalIgnoreCase);

    internal static bool IsRetryable(ODataError error)
        => error.ResponseStatusCode == 429 || error.ResponseStatusCode >= 500;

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
