// Copyright (c) DevInstance LLC. All rights reserved.

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Default <see cref="IMailProviderResolver"/>. Binds the <c>Mail</c> configuration section once at
/// construction and builds one provider per enabled entry via the registered
/// <see cref="IMailProviderFactory"/> instances.
/// </summary>
public sealed class MailProviderResolver : IMailProviderResolver
{
    private readonly Dictionary<string, IMailProvider> providers;
    private readonly string? defaultKey;

    public MailProviderResolver(IConfiguration configuration, IEnumerable<IMailProviderFactory> factories)
    {
        var options = new MailOptions();
        configuration.GetSection(MailOptions.SectionName).Bind(options);

        var factoryByType = new Dictionary<string, IMailProviderFactory>(StringComparer.OrdinalIgnoreCase);
        foreach (var factory in factories)
        {
            // Last registration wins rather than throwing: a duplicate here is a wiring mistake in
            // Program.cs, and taking the whole host down at startup over it helps nobody.
            factoryByType[factory.ProviderType] = factory;
        }

        defaultKey = options.DefaultProvider;
        providers = new Dictionary<string, IMailProvider>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in options.Providers)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) || !entry.Enabled)
            {
                continue;
            }

            if (providers.ContainsKey(entry.Key))
            {
                throw new MailProviderException(
                    $"Duplicate mail provider key '{entry.Key}' in {MailOptions.SectionName}:Providers. " +
                    "Keys are stored on connected accounts and must be unique.");
            }

            if (!factoryByType.TryGetValue(entry.Type ?? string.Empty, out var factory))
            {
                var known = factoryByType.Count == 0
                    ? "none registered"
                    : string.Join(", ", factoryByType.Keys.OrderBy(k => k));

                throw new MailProviderException(
                    $"Unknown mail provider Type '{entry.Type}' for key '{entry.Key}'. Registered types: {known}. " +
                    "Adapters register themselves via their Add{Vendor}MailProvider extension in Program.cs.");
            }

            try
            {
                providers[entry.Key] = factory.Create(entry);
            }
            catch (Exception ex)
            {
                // One bad entry must not take down the whole resolver — the app should still start
                // and report the problem in the UI. Mirrors AiProviderRepository.
                providers[entry.Key] = new UnavailableMailProvider(entry, ex.Message);
            }

        }
    }

    public IReadOnlyList<IMailProvider> GetConfigured() => providers.Values.ToArray();

    public bool HasAnyAvailable => providers.Values.Any(p => p.IsAvailable);

    public IMailProvider Resolve(string providerKey)
    {
        if (TryResolve(providerKey, out var provider))
        {
            return provider;
        }

        throw new MailProviderException(
            $"Mail provider '{providerKey}' is not configured. " +
            $"Configure it under {MailOptions.SectionName}:Providers, or reconnect the mailbox against a configured provider.");
    }

    public bool TryResolve(string providerKey, [NotNullWhen(true)] out IMailProvider? provider)
    {
        if (string.IsNullOrWhiteSpace(providerKey))
        {
            provider = null;
            return false;
        }

        return providers.TryGetValue(providerKey, out provider);
    }

    public IMailProvider ResolveDefault()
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

        throw new MailProviderException(available.Length == 0
            ? $"No usable mail provider is configured under {MailOptions.SectionName}:Providers."
            : $"Multiple mail providers are configured; set {MailOptions.SectionName}:DefaultProvider to choose one.");
    }

}
