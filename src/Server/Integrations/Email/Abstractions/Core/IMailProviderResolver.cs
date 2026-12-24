// Copyright (c) DevInstance LLC. All rights reserved.

using System.Diagnostics.CodeAnalysis;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Resolves the <see cref="IMailProvider"/> backing a connected mailbox account.
/// <para>
/// This is the only supported way to obtain a provider. Constructing one directly bypasses the
/// availability and capability checks, and sidesteps configuration entirely.
/// </para>
/// <para>
/// Built once at startup from the <c>Mail</c> configuration section, so a configuration change
/// needs a restart — deliberate, matching <c>IAiProviderRepository</c>: providers hold client
/// secrets and are shared across every request, and hot reload would mean re-validating them on
/// an arbitrary request thread.
/// </para>
/// <para>
/// <b>This is now the fallback path.</b> Provider configuration is primarily per organization, in
/// the <c>MailProviderSettings</c> table. Callers that have an organization in hand should use
/// <c>IOrganizationMailProviderResolver</c> in <c>Server.Services/Mail/</c>, which consults this
/// resolver only when the organization and its ancestors define nothing. The two direct users of
/// this interface are that resolver and nothing else — the anonymous push endpoint builds
/// parse-only instances straight from <see cref="IMailProviderFactory"/> instead.
/// </para>
/// </summary>
public interface IMailProviderResolver
{
    /// <summary>
    /// Every configured provider, including unavailable ones. Unusable entries are listed rather
    /// than hidden so the UI can say why a mailbox cannot be connected.
    /// </summary>
    IReadOnlyList<IMailProvider> GetConfigured();

    /// <summary>
    /// Resolves by configured key — the value stored on each connected account.
    /// </summary>
    /// <exception cref="MailProviderException">No provider is configured under that key.</exception>
    IMailProvider Resolve(string providerKey);

    /// <summary>
    /// Non-throwing form, for paths that must tolerate an account whose provider key was removed
    /// from configuration. That is a real scenario — an operator can delete a <c>Mail:Providers</c>
    /// entry while accounts still reference it — and it should degrade to a visible error on the
    /// account, not an unhandled exception in a background sync.
    /// </summary>
    bool TryResolve(string providerKey, [NotNullWhen(true)] out IMailProvider? provider);

    /// <summary>The provider named by <c>Mail:DefaultProvider</c>, or the only configured one.</summary>
    /// <exception cref="MailProviderException">No usable default exists.</exception>
    IMailProvider ResolveDefault();

    /// <summary>True when at least one configured provider is usable.</summary>
    bool HasAnyAvailable { get; }
}
