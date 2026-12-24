// Copyright (c) DevInstance LLC. All rights reserved.

using Xunit;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;
using DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Tests.Core;

/// <summary>
/// Provider orchestration: participant filtering on backfill, and cursor/paging on forward sync.
/// The Graph client is faked so these exercise the provider's own logic, not the SDK.
/// </summary>
public class GraphCalendarProviderTests
{
    private const string ProviderKey = "microsoft";

    private static readonly CalendarCredential Credential = new() { AccessToken = "token" };

    private static GraphCalendarProvider Provider(IGraphCalendarClient client)
        => new(ProviderKey, "Microsoft 365", client);

    private static GraphModels.Event EventWith(string iCalUid, string organizer, params string[] attendees)
        => new()
        {
            Id = $"id-{iCalUid}",
            ICalUId = iCalUid,
            Subject = "Meeting",
            Start = new GraphModels.DateTimeTimeZone { DateTime = "2026-07-20T15:00:00.0000000", TimeZone = "UTC" },
            End = new GraphModels.DateTimeTimeZone { DateTime = "2026-07-20T15:30:00.0000000", TimeZone = "UTC" },
            Organizer = new GraphModels.Recipient { EmailAddress = new GraphModels.EmailAddress { Address = organizer } },
            Attendees = attendees
                .Select(a => new GraphModels.Attendee { EmailAddress = new GraphModels.EmailAddress { Address = a } })
                .ToList()
        };

    [Fact]
    public async Task search_returns_only_events_involving_the_requested_participant()
    {
        var client = new FakeGraphCalendarClient().EnqueueView(new GraphEventBatch
        {
            Events = new List<GraphModels.Event>
            {
                EventWith("uid-match-attendee", "rep@contoso.com", "deal@customer.com"),
                EventWith("uid-match-organizer", "deal@customer.com", "rep@contoso.com"),
                EventWith("uid-unrelated", "rep@contoso.com", "someone-else@other.com")
            }
        });

        var query = new CalendarSearchQuery { ParticipantAddresses = new[] { "deal@customer.com" } };
        var page = await Provider(client).SearchEventsAsync(Credential, query);

        Assert.Equal(2, page.Events.Count);
        Assert.Contains(page.Events, e => e.ICalUid == "uid-match-attendee");
        Assert.Contains(page.Events, e => e.ICalUid == "uid-match-organizer");
        Assert.DoesNotContain(page.Events, e => e.ICalUid == "uid-unrelated");
    }

    [Fact]
    public async Task search_rejects_an_empty_participant_list()
    {
        var query = new CalendarSearchQuery { ParticipantAddresses = Array.Empty<string>() };

        await Assert.ThrowsAsync<CalendarProviderException>(
            () => Provider(new FakeGraphCalendarClient()).SearchEventsAsync(Credential, query));
    }

    [Fact]
    public async Task search_passes_through_the_next_page_cursor()
    {
        var client = new FakeGraphCalendarClient().EnqueueView(new GraphEventBatch
        {
            Events = new List<GraphModels.Event> { EventWith("uid1", "rep@contoso.com", "deal@customer.com") },
            NextLink = "view://page2"
        });

        var query = new CalendarSearchQuery { ParticipantAddresses = new[] { "deal@customer.com" } };
        var page = await Provider(client).SearchEventsAsync(Credential, query);

        Assert.Equal("view://page2", page.NextPageCursor);
        Assert.True(page.HasMore);
    }

    [Fact]
    public async Task first_sync_seeds_a_delta_cursor_and_returns_it_as_the_watermark()
    {
        var client = new FakeGraphCalendarClient().OnSeed(new GraphEventBatch
        {
            Events = new List<GraphModels.Event> { EventWith("uid1", "rep@contoso.com", "deal@customer.com") },
            DeltaLink = "delta://cursor-1"
        });

        var page = await Provider(client).ListSinceAsync(Credential, CalendarWatermark.None);

        Assert.Single(page.Events);
        Assert.NotNull(page.Watermark);
        Assert.Equal("delta://cursor-1", page.Watermark!.Cursor);
        Assert.Null(page.NextPageCursor);
        Assert.Contains("Seed", client.Calls);
    }

    [Fact]
    public async Task a_page_with_a_next_link_carries_it_and_emits_no_watermark()
    {
        // Mid-run: the watermark must not advance until the final page, or the remaining pages are
        // silently skipped next time.
        var client = new FakeGraphCalendarClient().OnSeed(new GraphEventBatch
        {
            Events = new List<GraphModels.Event> { EventWith("uid1", "rep@contoso.com", "deal@customer.com") },
            NextLink = "delta://page2"
        });

        var page = await Provider(client).ListSinceAsync(Credential, CalendarWatermark.None);

        Assert.Equal("delta://page2", page.NextPageCursor);
        Assert.Null(page.Watermark);
    }

    [Fact]
    public async Task follows_a_stored_delta_cursor_on_a_later_sync()
    {
        var client = new FakeGraphCalendarClient().OnLink("delta://cursor-1", new GraphEventBatch
        {
            Events = new List<GraphModels.Event> { EventWith("uid2", "rep@contoso.com", "deal@customer.com") },
            DeltaLink = "delta://cursor-2"
        });

        var page = await Provider(client).ListSinceAsync(Credential, CalendarWatermark.FromCursor("delta://cursor-1"));

        Assert.Equal("delta://cursor-2", page.Watermark!.Cursor);
        Assert.Contains("FollowDelta:delta://cursor-1", client.Calls);
    }

    [Fact]
    public async Task an_expired_cursor_reports_watermark_expired_rather_than_throwing()
    {
        var client = new FakeGraphCalendarClient { DeltaExpired = true };

        var page = await Provider(client).ListSinceAsync(Credential, CalendarWatermark.FromCursor("delta://stale"));

        Assert.True(page.WatermarkExpired);
        Assert.Empty(page.Events);
    }

    [Fact]
    public async Task removed_stubs_are_reported_by_id_instead_of_being_dropped()
    {
        var stub = new GraphModels.Event
        {
            Id = "id-gone",
            AdditionalData = new Dictionary<string, object> { ["@removed"] = new object() }
        };
        var client = new FakeGraphCalendarClient().OnLink("delta://cursor-1", new GraphEventBatch
        {
            Events = new List<GraphModels.Event> { EventWith("uid2", "rep@contoso.com", "deal@customer.com"), stub },
            DeltaLink = "delta://cursor-2"
        });

        var page = await Provider(client).ListSinceAsync(Credential, CalendarWatermark.FromCursor("delta://cursor-1"));

        Assert.Equal("uid2", Assert.Single(page.Events).ICalUid);
        Assert.Equal("id-gone", Assert.Single(page.RemovedEventIds));
    }
}
