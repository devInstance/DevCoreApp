// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// One party on a calendar event — the organizer or an attendee — normalized away from the
/// provider's wire format.
/// </summary>
public sealed class CalendarAttendee
{
    /// <summary>SMTP address, lower-cased by the adapter. Null for a party the provider gave no address.</summary>
    public string? Address { get; init; }

    public string? Name { get; init; }

    /// <summary>This party's response to the invitation.</summary>
    public CalendarResponseStatus Response { get; init; }

    public bool IsOrganizer { get; init; }
}

/// <summary>An invitee's response to a meeting request.</summary>
public enum CalendarResponseStatus
{
    /// <summary>No response recorded, or unknown.</summary>
    None = 0,

    /// <summary>This party is the organizer (implicitly attending).</summary>
    Organizer = 1,

    Accepted = 2,

    TentativelyAccepted = 3,

    Declined = 4,

    /// <summary>Invited but has not yet responded.</summary>
    NotResponded = 5
}
