// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// One configured mail provider entry.
/// </summary>
public class MailProviderOptions
{
    /// <summary>
    /// Stable identifier stored on every connected mailbox. Distinct from <see cref="Type"/>
    /// so the same vendor can be configured more than once under different keys; changing this
    /// value orphans existing connections.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Which implementation backs this entry — currently only <c>MicrosoftGraph</c>.</summary>
    public string Type { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public bool Enabled { get; set; } = true;

    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    /// <summary>
    /// Provider-specific directory/tenant identifier. For Microsoft this is the Entra tenant, or
    /// <c>common</c> to let users from any tenant consent.
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// Scopes requested at consent; empty means the adapter's defaults. Keep this to reading and sending: this
    /// integration never changes or deletes mail, and wider scopes make consent harder to justify to a
    /// customer's administrator.
    /// </summary>
    public List<string> Scopes { get; set; } = new();

    /// <summary>Overrides the provider's authority host. For proxies and sovereign clouds.</summary>
    public string? Authority { get; set; }

    /// <summary>Overrides the provider's API base URL. For proxies and sovereign clouds.</summary>
    public string? BaseUrl { get; set; }
}
