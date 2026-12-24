// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// Validated view of a <see cref="CalendarProviderOptions"/> entry for the Graph adapter.
/// <para>
/// Unlike the mail adapter this needs no client id or secret: a calendar connection reuses the
/// mailbox's OAuth grant, so the reader only ever receives an access token. The one thing worth
/// overriding is the Graph service root for sovereign clouds. Creation therefore never fails — the
/// provider is available whenever a <c>MicrosoftGraph</c> entry exists.
/// </para>
/// </summary>
internal sealed class GraphCalendarSettings
{
    public const string ProviderTypeName = "MicrosoftGraph";

    private GraphCalendarSettings(string baseUrl) => BaseUrl = baseUrl;

    /// <summary>
    /// Graph service root <em>including the version segment</em>, e.g.
    /// <c>https://graph.microsoft.com/v1.0</c>. <see cref="Microsoft.Graph.GraphServiceClient"/>
    /// expects the version here, not just the host.
    /// </summary>
    public string BaseUrl { get; }

    public static GraphCalendarSettings Create(CalendarProviderOptions options)
        => new(string.IsNullOrWhiteSpace(options.BaseUrl) ? "https://graph.microsoft.com/v1.0" : options.BaseUrl!.Trim());
}
