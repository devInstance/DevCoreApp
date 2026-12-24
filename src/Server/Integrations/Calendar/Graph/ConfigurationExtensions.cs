// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Extensions.DependencyInjection;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph;

public static class ConfigurationExtensions
{
    /// <summary>
    /// Registers the Microsoft Graph calendar adapter. Call after <c>AddCalendarIntegration()</c>:
    /// <code>
    /// builder.Services.AddCalendarIntegration();
    /// builder.Services.AddGraphCalendarProvider();
    /// </code>
    /// Registering the adapter does not by itself enable anything — a <c>Mail:Providers</c> entry
    /// with <c>Type: MicrosoftGraph</c> is what makes a provider appear.
    /// </summary>
    public static IServiceCollection AddGraphCalendarProvider(this IServiceCollection services)
    {
        services.AddHttpClient(GraphCalendarClient.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(100);
        });

        services.AddSingleton<ICalendarProviderFactory, GraphCalendarProviderFactory>();
        return services;
    }
}
