// Copyright (c) DevInstance LLC. All rights reserved.

using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// One Graph collection response: the events, plus whichever continuation link Graph returned.
/// Exactly one of <see cref="NextLink"/> and <see cref="DeltaLink"/> is set on a delta response —
/// next while pages remain, delta when the run is complete.
/// </summary>
internal sealed class GraphEventBatch
{
    public IReadOnlyList<GraphModels.Event> Events { get; init; } = Array.Empty<GraphModels.Event>();

    public string? NextLink { get; init; }

    public string? DeltaLink { get; init; }
}
