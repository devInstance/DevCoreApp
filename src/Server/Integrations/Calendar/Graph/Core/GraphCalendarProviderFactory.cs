// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// Builds <see cref="GraphCalendarProvider"/> instances for configuration entries whose <c>Type</c>
/// is <c>MicrosoftGraph</c>.
/// </summary>
public sealed class GraphCalendarProviderFactory : ICalendarProviderFactory
{
    private readonly IHttpClientFactory httpClientFactory;

    public GraphCalendarProviderFactory(IHttpClientFactory httpClientFactory)
        => this.httpClientFactory = httpClientFactory;

    public string ProviderType => GraphCalendarSettings.ProviderTypeName;

    public ICalendarProvider Create(CalendarProviderOptions options)
    {
        // The calendar reader needs no client id/secret — creation cannot fail on missing OAuth
        // config the way the mail adapter can. It is available whenever a MicrosoftGraph entry exists.
        var settings = GraphCalendarSettings.Create(options);

        return new GraphCalendarProvider(
            options.Key,
            options.DisplayName,
            new GraphCalendarClient(settings, httpClientFactory));
    }
}
