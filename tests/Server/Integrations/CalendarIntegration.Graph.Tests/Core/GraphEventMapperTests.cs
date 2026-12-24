// Copyright (c) DevInstance LLC. All rights reserved.

using Xunit;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Tests.Core;

/// <summary>
/// Mapping tests. Graph resources are plain classes, so these build them directly — the mapper is a
/// pure function, which is the whole point of keeping it separate from the client.
/// </summary>
public class GraphEventMapperTests
{
    private const string ProviderKey = "microsoft";

    private static GraphModels.DateTimeTimeZone Utc(string iso)
        => new() { DateTime = iso, TimeZone = "UTC" };

    private static GraphModels.Attendee Attendee(string address, string? name, GraphModels.ResponseType response)
        => new()
        {
            EmailAddress = new GraphModels.EmailAddress { Address = address, Name = name },
            Status = new GraphModels.ResponseStatus { Response = response },
            Type = GraphModels.AttendeeType.Required
        };

    private static GraphModels.Event ValidEvent() => new()
    {
        Id = "AAMkEvent1",
        ICalUId = "040000008200E00074C5B7101A82E008",
        SeriesMasterId = null,
        Subject = "Discovery call",
        BodyPreview = "Intro and needs",
        Start = Utc("2026-07-20T15:00:00.0000000"),
        End = Utc("2026-07-20T15:30:00.0000000"),
        IsAllDay = false,
        Location = new GraphModels.Location { DisplayName = "Teams" },
        IsOnlineMeeting = true,
        OnlineMeeting = new GraphModels.OnlineMeetingInfo { JoinUrl = "https://teams.example/join" },
        Organizer = new GraphModels.Recipient { EmailAddress = new GraphModels.EmailAddress { Address = "Rep@Contoso.com", Name = "Sales Rep" } },
        Attendees = new List<GraphModels.Attendee>
        {
            Attendee("Deal@Customer.com", "A Deal", GraphModels.ResponseType.Accepted),
            Attendee("colleague@contoso.com", "Colleague", GraphModels.ResponseType.NotResponded)
        },
        ResponseStatus = new GraphModels.ResponseStatus { Response = GraphModels.ResponseType.Organizer },
        IsCancelled = false,
        WebLink = "https://outlook.office365.com/calendar/item/AAMkEvent1"
    };

    [Fact]
    public void maps_every_field_from_a_complete_event()
    {
        var mapped = GraphEventMapper.Map(ValidEvent(), ProviderKey);

        Assert.NotNull(mapped);
        Assert.Equal(ProviderKey, mapped!.ProviderKey);
        Assert.Equal("040000008200E00074C5B7101A82E008", mapped.ICalUid);
        Assert.Equal("AAMkEvent1", mapped.ProviderEventId);
        Assert.Equal("Discovery call", mapped.Subject);
        Assert.Equal("Teams", mapped.Location);
        Assert.True(mapped.IsOnlineMeeting);
        Assert.Equal("https://teams.example/join", mapped.OnlineJoinUrl);
        Assert.False(mapped.IsAllDay);
        Assert.False(mapped.IsCancelled);
        Assert.Equal(CalendarResponseStatus.Organizer, mapped.OwnerResponse);
        Assert.Equal("https://outlook.office365.com/calendar/item/AAMkEvent1", mapped.WebLink);
    }

    [Fact]
    public void parses_start_and_end_as_utc()
    {
        var mapped = GraphEventMapper.Map(ValidEvent(), ProviderKey)!;

        Assert.Equal(DateTimeKind.Utc, mapped.StartUtc.Kind);
        Assert.Equal(new DateTime(2026, 7, 20, 15, 0, 0, DateTimeKind.Utc), mapped.StartUtc);
        Assert.Equal(new DateTime(2026, 7, 20, 15, 30, 0, DateTimeKind.Utc), mapped.EndUtc);
    }

    [Fact]
    public void lower_cases_participant_addresses()
    {
        var mapped = GraphEventMapper.Map(ValidEvent(), ProviderKey)!;

        Assert.Equal("rep@contoso.com", mapped.Organizer!.Address);
        Assert.Contains(mapped.Attendees, a => a.Address == "deal@customer.com");
    }

    [Fact]
    public void maps_each_attendee_response()
    {
        var mapped = GraphEventMapper.Map(ValidEvent(), ProviderKey)!;

        Assert.Equal(CalendarResponseStatus.Accepted,
            mapped.Attendees.Single(a => a.Address == "deal@customer.com").Response);
        Assert.Equal(CalendarResponseStatus.NotResponded,
            mapped.Attendees.Single(a => a.Address == "colleague@contoso.com").Response);
    }

    [Fact]
    public void skips_an_event_with_no_ical_uid()
    {
        // iCalUId is the cross-mailbox dedup key. Without it a later sync could not recognise the
        // same meeting and would record it twice — so it is skipped, not stored.
        var noUid = ValidEvent();
        noUid.ICalUId = null;

        Assert.Null(GraphEventMapper.Map(noUid, ProviderKey));
    }

    [Fact]
    public void carries_the_cancelled_flag()
    {
        var cancelled = ValidEvent();
        cancelled.IsCancelled = true;

        Assert.True(GraphEventMapper.Map(cancelled, ProviderKey)!.IsCancelled);
    }

    [Fact]
    public void a_removed_stub_from_a_real_delta_payload_is_recognised()
    {
        // Parsed through Kiota rather than built by hand: the whole fix rests on the "@removed"
        // marker surviving deserialization into AdditionalData, so that is what this pins.
        const string json = """{ "@removed": { "reason": "deleted" }, "id": "AAMkRemoved" }""";
        var node = new Microsoft.Kiota.Serialization.Json.JsonParseNode(
            System.Text.Json.JsonDocument.Parse(json).RootElement);

        var stub = node.GetObjectValue(GraphModels.Event.CreateFromDiscriminatorValue)!;

        Assert.True(GraphEventMapper.IsRemoved(stub));
        Assert.Equal("AAMkRemoved", stub.Id);
        Assert.False(GraphEventMapper.IsRemoved(ValidEvent()));
    }

    [Fact]
    public void maps_the_original_start_of_a_series_occurrence()
    {
        var graphEvent = ValidEvent();
        graphEvent.SeriesMasterId = "AAMkMaster";
        graphEvent.OriginalStart = new DateTimeOffset(2026, 7, 20, 15, 0, 0, TimeSpan.Zero);

        var mapped = GraphEventMapper.Map(graphEvent, ProviderKey)!;

        Assert.Equal(new DateTime(2026, 7, 20, 15, 0, 0, DateTimeKind.Utc), mapped.OriginalStartUtc);
        Assert.Equal(DateTimeKind.Utc, mapped.OriginalStartUtc!.Value.Kind);
        Assert.Null(GraphEventMapper.Map(ValidEvent(), ProviderKey)!.OriginalStartUtc);
    }
}
