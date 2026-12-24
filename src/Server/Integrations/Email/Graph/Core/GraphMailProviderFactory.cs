// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Builds <see cref="GraphMailProvider"/> instances for configuration entries whose
/// <c>Type</c> is <c>MicrosoftGraph</c>.
/// </summary>
public sealed class GraphMailProviderFactory : IMailProviderFactory
{
    private readonly IHttpClientFactory httpClientFactory;

    public GraphMailProviderFactory(IHttpClientFactory httpClientFactory)
        => this.httpClientFactory = httpClientFactory;

    public string ProviderType => GraphMailSettings.ProviderTypeName;

    public IMailProvider Create(MailProviderOptions options)
    {
        var settings = GraphMailSettings.TryCreate(options, out var error);

        // Unusable configuration produces a provider that explains itself, rather than an
        // exception that removes it from the list entirely.
        if (settings is null)
        {
            return new GraphMailProvider(options.Key, options.DisplayName, error!);
        }

        return new GraphMailProvider(
            options.Key,
            options.DisplayName,
            settings,
            new GraphTokenClient(settings, httpClientFactory),
            new GraphMailClient(settings, httpClientFactory));
    }

    /// <inheritdoc />
    /// <remarks>
    /// Graph's notification parsing and validation handshake are pure functions over the request —
    /// see <c>GraphMailProvider.GetSubscriptionValidationResponse</c>/<c>ParseNotifications</c>,
    /// which are already documented as working on an unconfigured instance because they are reached
    /// from an anonymous endpoint. So the "unavailable" provider is exactly the right shape here:
    /// those two members work, every other one throws.
    /// </remarks>
    public IMailProvider CreateForNotifications()
        => new GraphMailProvider(
            GraphMailSettings.ProviderTypeName,
            "Microsoft 365",
            "This instance parses notifications only and has no credentials attached.");
}
