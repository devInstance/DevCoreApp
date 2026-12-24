// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// An operation was requested that this provider does not declare in
/// <see cref="IMailProvider.Capabilities"/> — creating a push subscription against an adapter that
/// only polls, for example.
/// <para>
/// This is a caller bug, not a runtime condition: check the capability first. It exists so an
/// adapter fails loudly instead of silently doing nothing and leaving the caller believing push
/// is active.
/// </para>
/// </summary>
public sealed class MailCapabilityNotSupportedException : MailProviderException
{
    public MailCapabilityNotSupportedException(string providerKey, MailProviderCapabilities capability)
        : base($"Mail provider '{providerKey}' does not support {capability}.")
    {
        ProviderKey = providerKey;
        Capability = capability;
    }

    public string ProviderKey { get; }

    public MailProviderCapabilities Capability { get; }
}
