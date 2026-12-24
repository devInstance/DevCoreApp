// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Graph.Models.ODataErrors;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// Internal signal that a delta cursor has expired (Graph answers with 410 Gone). Caught inside the
/// provider and turned into <see cref="CalendarSyncPage.WatermarkExpired"/>, which drives a bounded
/// timestamp re-seed rather than a full re-crawl. Never escapes the adapter.
/// </summary>
internal sealed class GraphCalendarSyncStateExpiredException : Exception
{
    public GraphCalendarSyncStateExpiredException(ODataError inner)
        : base("The Graph calendar delta cursor has expired.", inner)
    {
    }
}
