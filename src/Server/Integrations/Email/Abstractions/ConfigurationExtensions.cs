// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Extensions.DependencyInjection;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email;

/// <summary>
/// DI registration for the email integration port. Named to match the
/// <c>ConfigurationExtensions</c> files in the email and storage provider projects.
/// </summary>
public static class ConfigurationExtensions
{
    /// <summary>
    /// Registers the provider resolver. Call once, then call each adapter's own
    /// <c>Add{Vendor}MailProvider</c> to register the factories it resolves through:
    /// <code>
    /// builder.Services.AddEmailIntegration();
    /// builder.Services.AddGraphMailProvider();
    /// </code>
    /// <para>
    /// Order does not matter — the resolver is a singleton that reads the registered factories
    /// when it is first constructed, not when it is registered.
    /// </para>
    /// <para>
    /// Registering no adapters is valid: the resolver reports nothing configured and the UI
    /// offers no mailbox to connect. That is the correct state for a deployment that has not
    /// enabled the integration, and for the <c>ServiceMocks</c> configuration.
    /// </para>
    /// </summary>
    public static IServiceCollection AddEmailIntegration(this IServiceCollection services)
    {
        // Singleton: built once from configuration, holds one provider instance per key for the
        // process lifetime. Providers must be thread-safe.
        services.AddSingleton<IMailProviderResolver, MailProviderResolver>();
        return services;
    }
}
