// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// A calendar event normalized away from any provider's wire format.
/// <para>
/// All <see cref="DateTime"/> values are UTC with <c>Kind = Utc</c>. Adapters convert provider
/// timestamps; nothing downstream re-interprets them.
/// </para>
/// </summary>
public sealed class CalendarEvent
{
    /// <summary>The configured provider key this event came from. Scopes provider-scoped ids.</summary>
    public required string ProviderKey { get; init; }

    /// <summary>
    /// The event's <c>iCalUId</c> — stable across mailboxes and identical on every attendee's copy
    /// of the same meeting. This is the cross-mailbox half of a consumer's deduplication key
    /// (typically <c>(owner, ICalUid, StartUtc)</c>). Never deduplicate on <see cref="ProviderEventId"/>,
    /// which is mailbox-scoped.
    /// <para>
    /// For a recurring series every occurrence shares this value; <see cref="StartUtc"/> is what
    /// distinguishes them, which is why the dedup key includes it.
    /// </para>
    /// </summary>
    public required string ICalUid { get; init; }

    /// <summary>
    /// The provider's own event identifier. Opaque, provider- and mailbox-scoped, useful only for
    /// re-fetching this event from the same mailbox.
    /// </summary>
    public string? ProviderEventId { get; init; }

    /// <summary>The recurring series' master id, when this is one occurrence of a series.</summary>
    public string? SeriesMasterId { get; init; }

    /// <summary>
    /// For one occurrence of a recurring series: the start it was scheduled for by the series
    /// pattern, UTC — unchanged when that single occurrence is moved, so it identifies the
    /// occurrence across a reschedule. Null for a single (non-recurring) meeting.
    /// </summary>
    public DateTime? OriginalStartUtc { get; init; }

    public string? Subject { get; init; }

    public string? Location { get; init; }

    /// <summary>A short plain-text preview of the event body, returned cheaply by collection calls.</summary>
    public string? BodyPreview { get; init; }

    /// <summary>
    /// The full plain-text body. Null on events returned by search and sync — call
    /// <see cref="ICalendarProvider.GetEventAsync"/> for an event worth storing.
    /// </summary>
    public string? BodyText { get; init; }

    public bool IsOnlineMeeting { get; init; }

    /// <summary>Join URL for an online meeting (Teams etc.), when the provider supplies one.</summary>
    public string? OnlineJoinUrl { get; init; }

    /// <summary>Start time, UTC.</summary>
    public DateTime StartUtc { get; init; }

    /// <summary>End time, UTC.</summary>
    public DateTime EndUtc { get; init; }

    public bool IsAllDay { get; init; }

    /// <summary>The event's original IANA/Windows time zone id, for display context. Optional.</summary>
    public string? TimeZoneId { get; init; }

    public CalendarAttendee? Organizer { get; init; }

    public IReadOnlyList<CalendarAttendee> Attendees { get; init; } = Array.Empty<CalendarAttendee>();

    /// <summary>The connected mailbox owner's own response to this event.</summary>
    public CalendarResponseStatus OwnerResponse { get; init; }

    /// <summary>True when the event has been cancelled. A cancelled event leaves the card and timeline.</summary>
    public bool IsCancelled { get; init; }

    /// <summary>Deep link opening the event in the provider's web client, when it supplies one.</summary>
    public string? WebLink { get; init; }

    /// <summary>
    /// Every party on the event — organizer plus attendees. Used to find the counterparty by
    /// eliminating internal addresses, exactly as the mail matcher does.
    /// </summary>
    public IEnumerable<CalendarAttendee> AllParticipants()
    {
        if (Organizer is not null)
        {
            yield return Organizer;
        }

        foreach (var attendee in Attendees)
        {
            yield return attendee;
        }
    }
}
