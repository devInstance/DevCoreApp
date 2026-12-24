// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// Builds <see cref="ICalendarProvider"/> instances of one vendor type from configuration.
/// <para>
/// Each adapter project registers exactly one of these through its own
/// <c>Add{Vendor}CalendarProvider</c> extension. <see cref="ICalendarProviderResolver"/> collects
/// them all and matches each configured entry's <c>Type</c> against <see cref="ProviderType"/> —
/// the same indirection the mail port uses to keep this project free of vendor references.
/// </para>
/// </summary>
public interface ICalendarProviderFactory
{
    /// <summary>The <c>Type</c> value this factory answers to, e.g. <c>MicrosoftGraph</c>. Case-insensitive.</summary>
    string ProviderType { get; }

    /// <summary>
    /// Creates a provider for one configured entry. For merely unusable configuration, return an
    /// instance reporting <see cref="ICalendarProvider.IsAvailable"/> false with a reason rather than
    /// throwing, so the UI can explain the problem.
    /// </summary>
    ICalendarProvider Create(CalendarProviderOptions options);
}
