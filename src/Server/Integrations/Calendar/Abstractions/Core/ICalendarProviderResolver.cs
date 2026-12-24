// Copyright (c) DevInstance LLC. All rights reserved.

using System.Diagnostics.CodeAnalysis;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// Resolves the <see cref="ICalendarProvider"/> backing a connected mailbox account.
/// <para>
/// The only supported way to obtain a provider. Built once at startup from the shared <c>Mail</c>
/// configuration section, so a configuration change needs a restart — matching the mail resolver.
/// </para>
/// </summary>
public interface ICalendarProviderResolver
{
    /// <summary>Every configured provider, including unavailable ones (listed, not hidden).</summary>
    IReadOnlyList<ICalendarProvider> GetConfigured();

    /// <summary>
    /// Resolves by configured key — the value stored on each connected account.
    /// </summary>
    /// <exception cref="CalendarProviderException">No provider is configured under that key.</exception>
    ICalendarProvider Resolve(string providerKey);

    /// <summary>
    /// Non-throwing form, for paths that must tolerate an account whose provider key was removed from
    /// configuration — it degrades to a visible error on the account, not an unhandled exception in a
    /// background sync.
    /// </summary>
    bool TryResolve(string providerKey, [NotNullWhen(true)] out ICalendarProvider? provider);

    /// <summary>The provider named by <c>Mail:DefaultProvider</c>, or the only configured one.</summary>
    /// <exception cref="CalendarProviderException">No usable default exists.</exception>
    ICalendarProvider ResolveDefault();

    /// <summary>True when at least one configured provider is usable.</summary>
    bool HasAnyAvailable { get; }
}
