// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Extensions.DependencyInjection;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar;

/// <summary>
/// DI registration for the calendar integration port. Named to match the
/// <c>ConfigurationExtensions</c> files across the integration and provider projects.
/// </summary>
public static class ConfigurationExtensions
{
    /// <summary>
    /// Registers the calendar provider resolver. Call once, then call each adapter's own
    /// <c>Add{Vendor}CalendarProvider</c> to register the factories it resolves through:
    /// <code>
    /// builder.Services.AddCalendarIntegration();
    /// builder.Services.AddGraphCalendarProvider();
    /// </code>
    /// Order does not matter — the resolver is a singleton that reads the registered factories when
    /// first constructed. Registering no adapters is valid (nothing configured; correct for a
    /// deployment that has not enabled the integration and for <c>ServiceMocks</c>).
    /// </summary>
    public static IServiceCollection AddCalendarIntegration(this IServiceCollection services)
    {
        services.AddSingleton<ICalendarProviderResolver, CalendarProviderResolver>();
        return services;
    }
}
