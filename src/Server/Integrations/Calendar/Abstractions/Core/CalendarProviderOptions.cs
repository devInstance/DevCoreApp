// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// One configured provider entry as the calendar port sees it — a projection of the shared
/// <c>Mail:Providers</c> entry down to the fields a credential-less reader uses. The binder ignores
/// the OAuth fields (<c>ClientId</c>, <c>ClientSecret</c>, <c>Scopes</c>) that are also present.
/// </summary>
public class CalendarProviderOptions
{
    /// <summary>Stable identifier — the same key a mailbox is connected under.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Which implementation backs this entry — currently only <c>MicrosoftGraph</c>.</summary>
    public string Type { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>Overrides the provider's API base URL. For proxies and sovereign clouds.</summary>
    public string? BaseUrl { get; set; }
}
