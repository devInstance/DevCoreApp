// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Root of the "Mail" configuration section.
/// <code>
/// "Mail": {
///   "DefaultProvider": "microsoft",
///   "Providers": [
///     {
///       "Key": "microsoft",
///       "Type": "MicrosoftGraph",
///       "DisplayName": "Microsoft 365",
///       "Enabled": true,
///       "ClientId": "...",
///       "ClientSecret": "...",
///       "TenantId": "common",
///       "Scopes": [ "offline_access", "https://graph.microsoft.com/Mail.Read", "https://graph.microsoft.com/User.Read" ]
///     }
///   ]
/// }
/// </code>
/// </summary>
public class MailOptions
{
    public const string SectionName = "Mail";

    public string? DefaultProvider { get; set; }

    public List<MailProviderOptions> Providers { get; set; } = new();
}
