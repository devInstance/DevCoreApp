// Copyright (c) DevInstance LLC. All rights reserved.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

/// <summary>
/// Converts Graph event resources into the port's normalized model.
/// <para>
/// This is where the vendor boundary is enforced: <see cref="GraphModels.Event"/> goes in,
/// <see cref="CalendarEvent"/> comes out, and nothing downstream ever sees a Graph type.
/// </para>
/// </summary>
internal static partial class GraphEventMapper
{
    /// <summary>
    /// Maps a Graph event, or returns null when it cannot be represented.
    /// <para>
    /// Null means "skip this one", not "fail the sync". The hard requirement is <c>iCalUId</c>, the
    /// cross-mailbox half of the dedup key — without it a later sync could not recognise the same
    /// meeting and would record it twice.
    /// </para>
    /// </summary>
    /// <summary>
    /// True for a delta "@removed" entry — the event was deleted, or left the sync window. Graph
    /// sends these with only <c>id</c> populated; the marker itself lands in AdditionalData.
    /// </summary>
    public static bool IsRemoved(GraphModels.Event graphEvent)
        => graphEvent.AdditionalData?.ContainsKey("@removed") == true;

    public static CalendarEvent? Map(GraphModels.Event graphEvent, string providerKey)
    {
        var iCalUid = graphEvent.ICalUId?.Trim();
        if (string.IsNullOrEmpty(iCalUid))
        {
            return null;
        }

        var organizer = MapOrganizer(graphEvent.Organizer);
        var attendees = MapAttendees(graphEvent.Attendees);

        return new CalendarEvent
        {
            ProviderKey = providerKey,
            ICalUid = iCalUid,
            ProviderEventId = graphEvent.Id,
            SeriesMasterId = graphEvent.SeriesMasterId,
            OriginalStartUtc = graphEvent.OriginalStart?.UtcDateTime is { } original
                ? DateTime.SpecifyKind(original, DateTimeKind.Utc)
                : null,

            Subject = Normalize(graphEvent.Subject),
            Location = Normalize(graphEvent.Location?.DisplayName),
            BodyPreview = Normalize(graphEvent.BodyPreview),
            BodyText = ExtractBodyText(graphEvent.Body),

            IsOnlineMeeting = graphEvent.IsOnlineMeeting ?? false,
            OnlineJoinUrl = graphEvent.OnlineMeeting?.JoinUrl,

            StartUtc = ToUtc(graphEvent.Start),
            EndUtc = ToUtc(graphEvent.End),
            IsAllDay = graphEvent.IsAllDay ?? false,
            TimeZoneId = graphEvent.Start?.TimeZone,

            Organizer = organizer,
            Attendees = attendees,
            OwnerResponse = MapResponse(graphEvent.ResponseStatus?.Response),
            IsCancelled = graphEvent.IsCancelled ?? false,
            WebLink = graphEvent.WebLink
        };
    }

    private static CalendarAttendee? MapOrganizer(GraphModels.Recipient? organizer)
    {
        var address = organizer?.EmailAddress?.Address?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(address))
        {
            return null;
        }

        return new CalendarAttendee
        {
            Address = address,
            Name = organizer?.EmailAddress?.Name,
            Response = CalendarResponseStatus.Organizer,
            IsOrganizer = true
        };
    }

    private static IReadOnlyList<CalendarAttendee> MapAttendees(List<GraphModels.Attendee>? attendees)
    {
        if (attendees is null || attendees.Count == 0)
        {
            return Array.Empty<CalendarAttendee>();
        }

        var mapped = new List<CalendarAttendee>(attendees.Count);
        foreach (var attendee in attendees)
        {
            var address = attendee.EmailAddress?.Address?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(address))
            {
                continue;
            }

            mapped.Add(new CalendarAttendee
            {
                Address = address,
                Name = attendee.EmailAddress?.Name,
                Response = MapResponse(attendee.Status?.Response),
                IsOrganizer = false
            });
        }

        return mapped;
    }

    internal static CalendarResponseStatus MapResponse(GraphModels.ResponseType? response) => response switch
    {
        GraphModels.ResponseType.Organizer => CalendarResponseStatus.Organizer,
        GraphModels.ResponseType.Accepted => CalendarResponseStatus.Accepted,
        GraphModels.ResponseType.TentativelyAccepted => CalendarResponseStatus.TentativelyAccepted,
        GraphModels.ResponseType.Declined => CalendarResponseStatus.Declined,
        GraphModels.ResponseType.NotResponded => CalendarResponseStatus.NotResponded,
        _ => CalendarResponseStatus.None
    };

    /// <summary>
    /// Converts a Graph <see cref="GraphModels.DateTimeTimeZone"/> to a UTC <see cref="DateTime"/>.
    /// <para>
    /// The client requests <c>Prefer: outlook.timezone="UTC"</c>, so the returned string is UTC;
    /// this parses it and stamps <c>Kind = Utc</c>. Postgres rejects a non-UTC kind on a
    /// <c>timestamp with time zone</c> column, so this must not be left to chance.
    /// </para>
    /// </summary>
    internal static DateTime ToUtc(GraphModels.DateTimeTimeZone? value)
    {
        var raw = value?.DateTime;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return DateTime.SpecifyKind(default, DateTimeKind.Utc);
        }

        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        return DateTime.SpecifyKind(default, DateTimeKind.Utc);
    }

    internal static string? ExtractBodyText(GraphModels.ItemBody? body)
    {
        var content = body?.Content;
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        return body!.ContentType == GraphModels.BodyType.Html
            ? HtmlToText(content)
            : Normalize(content);
    }

    /// <summary>
    /// Minimal HTML-to-text reduction — the same approach as the mail mapper. Deliberately not a full
    /// parser: this feeds AI summarisation and search, which want readable prose, not fidelity.
    /// </summary>
    internal static string HtmlToText(string html)
    {
        var text = ScriptOrStyleRegex().Replace(html, " ");
        text = BreakRegex().Replace(text, "\n");
        text = BlockCloseRegex().Replace(text, "\n");
        text = TagRegex().Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        text = HorizontalWhitespaceRegex().Replace(text, " ");
        text = ExcessNewlineRegex().Replace(text, "\n\n");
        return Normalize(text) ?? string.Empty;
    }

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var cleaned = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            cleaned.Append(ch switch
            {
                ' ' or '​' or '‌' or '‍' or '﻿' => ' ',
                _ => ch
            });
        }

        var result = cleaned.ToString().Trim();
        return result.Length == 0 ? null : result;
    }

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptOrStyleRegex();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakRegex();

    [GeneratedRegex(@"</(p|div|tr|li|h[1-6]|table|blockquote)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockCloseRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Singleline)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"[^\S\n]+")]
    private static partial Regex HorizontalWhitespaceRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExcessNewlineRegex();
}
