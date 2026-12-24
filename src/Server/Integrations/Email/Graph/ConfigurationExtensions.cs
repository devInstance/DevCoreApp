// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Extensions.DependencyInjection;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph;

public static class ConfigurationExtensions
{
    /// <summary>
    /// Registers the Microsoft Graph adapter. Call after <c>AddEmailIntegration()</c>:
    /// <code>
    /// builder.Services.AddEmailIntegration();
    /// builder.Services.AddGraphMailProvider();
    /// </code>
    /// <para>
    /// Registering the adapter does not by itself enable anything — a <c>Mail:Providers</c> entry
    /// with <c>Type: MicrosoftGraph</c> and valid credentials is what makes a provider appear.
    /// </para>
    /// </summary>
    public static IServiceCollection AddGraphMailProvider(this IServiceCollection services)
    {
        // Named clients so Graph and token traffic get their own connection pools and timeouts,
        // matching how WebhookDelivery is registered.
        services.AddHttpClient(GraphMailClient.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(100);
        });

        services.AddHttpClient(GraphTokenClient.HttpClientName, client =>
        {
            // Token calls are small and on the interactive connect path; failing fast beats
            // holding a user on a spinner.
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        services.AddSingleton<IMailProviderFactory, GraphMailProviderFactory>();
        return services;
    }
}
