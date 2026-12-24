// Copyright (c) DevInstance LLC. All rights reserved.

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// Default <see cref="ICalendarProviderResolver"/>. Binds the shared <c>Mail</c> configuration
/// section once at construction and builds one provider per enabled entry via the registered
/// <see cref="ICalendarProviderFactory"/> instances. Mirrors <c>MailProviderResolver</c>.
/// </summary>
public sealed class CalendarProviderResolver : ICalendarProviderResolver
{
    private readonly Dictionary<string, ICalendarProvider> providers;
    private readonly string? defaultKey;

    public CalendarProviderResolver(IConfiguration configuration, IEnumerable<ICalendarProviderFactory> factories)
    {
        var options = new CalendarOptions();
        configuration.GetSection(CalendarOptions.SectionName).Bind(options);

        var factoryByType = new Dictionary<string, ICalendarProviderFactory>(StringComparer.OrdinalIgnoreCase);
        foreach (var factory in factories)
        {
            // Last registration wins rather than throwing: a duplicate is a Program.cs wiring
            // mistake, and taking the host down at startup over it helps nobody.
            factoryByType[factory.ProviderType] = factory;
        }

        defaultKey = options.DefaultProvider;
        providers = new Dictionary<string, ICalendarProvider>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in options.Providers)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) || !entry.Enabled)
            {
                continue;
            }

            if (providers.ContainsKey(entry.Key))
            {
                throw new CalendarProviderException(
                    $"Duplicate provider key '{entry.Key}' in {CalendarOptions.SectionName}:Providers. " +
                    "Keys are stored on connected accounts and must be unique.");
            }

            if (!factoryByType.TryGetValue(entry.Type ?? string.Empty, out var factory))
            {
                var known = factoryByType.Count == 0
                    ? "none registered"
                    : string.Join(", ", factoryByType.Keys.OrderBy(k => k));

                throw new CalendarProviderException(
                    $"Unknown calendar provider Type '{entry.Type}' for key '{entry.Key}'. Registered types: {known}. " +
                    "Adapters register themselves via their Add{Vendor}CalendarProvider extension in Program.cs.");
            }

            try
            {
                providers[entry.Key] = factory.Create(entry);
            }
            catch (Exception ex)
            {
                // One bad entry must not take down the whole resolver — the app should still start
                // and report the problem. Mirrors MailProviderResolver.
                providers[entry.Key] = new UnavailableCalendarProvider(entry, ex.Message);
            }
        }
    }

    public IReadOnlyList<ICalendarProvider> GetConfigured() => providers.Values.ToArray();

    public bool HasAnyAvailable => providers.Values.Any(p => p.IsAvailable);

    public ICalendarProvider Resolve(string providerKey)
    {
        if (TryResolve(providerKey, out var provider))
        {
            return provider;
        }

        throw new CalendarProviderException(
            $"Calendar provider '{providerKey}' is not configured. " +
            $"Configure it under {CalendarOptions.SectionName}:Providers, or reconnect the mailbox against a configured provider.");
    }

    public bool TryResolve(string providerKey, [NotNullWhen(true)] out ICalendarProvider? provider)
    {
        if (string.IsNullOrWhiteSpace(providerKey))
        {
            provider = null;
            return false;
        }

        return providers.TryGetValue(providerKey, out provider);
    }

    public ICalendarProvider ResolveDefault()
    {
        if (!string.IsNullOrWhiteSpace(defaultKey))
        {
            return Resolve(defaultKey);
        }

        var available = providers.Values.Where(p => p.IsAvailable).ToArray();
        if (available.Length == 1)
        {
            return available[0];
        }

        throw new CalendarProviderException(available.Length == 0
            ? $"No usable calendar provider is configured under {CalendarOptions.SectionName}:Providers."
            : $"Multiple calendar providers are configured; set {CalendarOptions.SectionName}:DefaultProvider to choose one.");
    }
}
