// Copyright (c) DevInstance LLC. All rights reserved.

using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// One Graph collection response: the messages, plus whichever continuation link Graph returned.
/// Exactly one of <see cref="NextLink"/> and <see cref="DeltaLink"/> is set on a delta response —
/// next while pages remain, delta when the run is complete.
/// </summary>
internal sealed class GraphMessageBatch
{
    public IReadOnlyList<GraphModels.Message> Messages { get; init; } = Array.Empty<GraphModels.Message>();

    public string? NextLink { get; init; }

    public string? DeltaLink { get; init; }
}
