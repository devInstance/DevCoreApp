// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>The provider is rate-limiting. Carries the provider's own backoff hint when supplied.</summary>
public sealed class CalendarThrottledException : CalendarProviderException
{
    public CalendarThrottledException(string message, TimeSpan? retryAfter = null, Exception? innerException = null)
        : base(message, innerException)
    {
        RetryAfter = retryAfter;
    }

    /// <summary>How long the provider asked us to wait. Honour this rather than backing off blindly.</summary>
    public TimeSpan? RetryAfter { get; }
}
