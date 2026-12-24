// Copyright (c) DevInstance LLC. All rights reserved.

using System.Text.Json;
using System.Text.Json.Serialization;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Encodes where a sync run has got to, serialized into the port's opaque cursor and watermark
/// strings.
/// <para>
/// Graph has no mailbox-wide message delta — delta is per mail folder. Covering both received and
/// sent mail therefore means tracking <em>two</em> delta links, Inbox and SentItems, and walking
/// them in sequence. The port exposes a single opaque string, so both links plus the current
/// position ride inside this JSON blob. Callers never parse it, which is exactly why the port
/// declares cursors opaque.
/// </para>
/// </summary>
internal sealed class GraphSyncCursor
{
    public const string InboxPhase = "inbox";
    public const string SentPhase = "sent";

    /// <summary>Which folder the run is currently walking — <see cref="InboxPhase"/> or <see cref="SentPhase"/>.</summary>
    [JsonPropertyName("phase")]
    public string Phase { get; set; } = InboxPhase;

    /// <summary>Graph <c>@odata.nextLink</c> for the page currently being walked, if any.</summary>
    [JsonPropertyName("next")]
    public string? NextLink { get; set; }

    /// <summary>Latest Inbox <c>@odata.deltaLink</c>. Carried across phases so the final watermark has both.</summary>
    [JsonPropertyName("inbox")]
    public string? InboxDeltaLink { get; set; }

    /// <summary>Latest SentItems <c>@odata.deltaLink</c>.</summary>
    [JsonPropertyName("sent")]
    public string? SentDeltaLink { get; set; }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string Serialize() => JsonSerializer.Serialize(this, SerializerOptions);

    /// <summary>
    /// Parses a cursor. Returns null for null/blank input, and also for anything unparseable —
    /// a corrupt or foreign cursor is treated as "start over from the watermark" rather than a
    /// hard failure, because the alternative is a mailbox that can never sync again.
    /// </summary>
    public static GraphSyncCursor? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<GraphSyncCursor>(value, SerializerOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Builds the starting cursor for a run resuming from <paramref name="watermark"/>. A
    /// checkpoint (a watermark saved mid-run) keeps its phase and next link, so the run continues
    /// where it stopped; a completed run's watermark has neither and starts at the Inbox.
    /// </summary>
    public static GraphSyncCursor FromWatermark(MailWatermark watermark)
    {
        var parsed = Parse(watermark.Cursor);
        return new GraphSyncCursor
        {
            Phase = parsed?.Phase == SentPhase ? SentPhase : InboxPhase,
            NextLink = parsed?.NextLink,
            InboxDeltaLink = parsed?.InboxDeltaLink,
            SentDeltaLink = parsed?.SentDeltaLink
        };
    }

    /// <summary>The durable watermark for a completed run.</summary>
    public MailWatermark ToWatermark()
        => MailWatermark.FromCursor(new GraphSyncCursor
        {
            Phase = InboxPhase,
            InboxDeltaLink = InboxDeltaLink,
            SentDeltaLink = SentDeltaLink
        }.Serialize());
}
