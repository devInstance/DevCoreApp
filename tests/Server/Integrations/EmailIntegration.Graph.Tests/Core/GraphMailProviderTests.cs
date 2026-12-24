// Copyright (c) DevInstance LLC. All rights reserved.

using Xunit;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Tests.Core;

/// <summary>
/// Provider orchestration against a scripted Graph client: paging, the Inbox→SentItems walk,
/// cursor/watermark discipline, and diagnostics.
/// </summary>
public class GraphMailProviderTests
{
    private const string ProviderKey = "microsoft";

    private static readonly MailCredential Credential = new() { AccessToken = "token" };

    private static GraphMailSettings Settings()
    {
        var settings = GraphMailSettings.TryCreate(new MailProviderOptions
        {
            Key = ProviderKey,
            Type = "MicrosoftGraph",
            ClientId = "client",
            ClientSecret = "secret",
            Scopes = { "offline_access", "https://graph.microsoft.com/Mail.Read" }
        }, out var error);

        Assert.Null(error);
        return settings!;
    }

    private static GraphMailProvider Provider(FakeGraphMailClient client)
    {
        var settings = Settings();
        return new GraphMailProvider(
            ProviderKey, "Microsoft 365", settings,
            new GraphTokenClient(settings, new StubHttpClientFactory()), client);
    }

    private static GraphModels.Message Message(string internetMessageId, string? id = null) => new()
    {
        Id = id ?? internetMessageId,
        InternetMessageId = internetMessageId,
        SentDateTime = new DateTimeOffset(2026, 7, 20, 12, 0, 0, TimeSpan.Zero),
        From = new GraphModels.Recipient
        {
            EmailAddress = new GraphModels.EmailAddress { Address = "someone@customer.com" }
        }
    };

    private static GraphMessageBatch Batch(string? next = null, string? delta = null, params GraphModels.Message[] messages)
        => new() { Messages = messages, NextLink = next, DeltaLink = delta };

    // ---- Capabilities -----------------------------------------------------------------------

    [Fact]
    public void declares_search_incremental_sync_and_push_but_not_token_revocation()
    {
        // Entra exposes no RFC 7009 refresh-token revocation endpoint. Declaring the capability
        // would let callers believe disconnect kills the token at Microsoft, which it does not.
        var provider = Provider(new FakeGraphMailClient());

        Assert.True(provider.Capabilities.HasFlag(MailProviderCapabilities.Search));
        Assert.True(provider.Capabilities.HasFlag(MailProviderCapabilities.IncrementalSync));
        Assert.True(provider.Capabilities.HasFlag(MailProviderCapabilities.PushNotifications));
        Assert.False(provider.Capabilities.HasFlag(MailProviderCapabilities.TokenRevocation));
    }

    // ---- Mailbox address --------------------------------------------------------------------

    [Fact]
    public async Task reports_the_mailbox_address_for_direction_computation()
    {
        var provider = Provider(new FakeGraphMailClient());

        var account = await provider.GetAccountAsync(Credential);

        Assert.Equal("rep@contoso.com", account.EmailAddress);
        Assert.Equal("u1", account.ExternalAccountId);
    }

    [Fact]
    public async Task falls_back_to_user_principal_name_when_mail_is_null()
    {
        var client = new FakeGraphMailClient
        {
            User = new GraphModels.User { Mail = null, UserPrincipalName = "rep@contoso.onmicrosoft.com" }
        };

        var account = await Provider(client).GetAccountAsync(Credential);

        Assert.Equal("rep@contoso.onmicrosoft.com", account.EmailAddress);
    }

    [Fact]
    public async Task fails_clearly_when_the_account_has_no_mailbox()
    {
        var client = new FakeGraphMailClient { User = new GraphModels.User() };

        var ex = await Assert.ThrowsAsync<MailProviderException>(
            () => Provider(client).GetAccountAsync(Credential));

        Assert.Contains("mailbox", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Diagnostics ------------------------------------------------------------------------

    [Fact]
    public async Task connectivity_check_succeeds_against_a_reachable_mailbox()
    {
        var result = await Provider(new FakeGraphMailClient()).CheckConnectivityAsync(Credential);

        Assert.True(result.Success);
        Assert.Equal("rep@contoso.com", result.MailboxAddress);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task connectivity_check_reports_failure_instead_of_throwing()
    {
        // Contract: diagnostics never throw. A caller asking "is this account healthy?" must not
        // have to wrap the call.
        var client = new FakeGraphMailClient { GetMeThrows = new HttpRequestException("network down") };

        var result = await Provider(client).CheckConnectivityAsync(Credential);

        Assert.False(result.Success);
        Assert.Contains("network down", result.Error);
        Assert.False(result.RequiresReauthorization);
    }

    [Fact]
    public async Task connectivity_check_flags_when_the_user_must_reconnect()
    {
        var client = new FakeGraphMailClient
        {
            GetMeThrows = new MailAuthorizationRequiredException("consent revoked")
        };

        var result = await Provider(client).CheckConnectivityAsync(Credential);

        Assert.False(result.Success);
        Assert.True(result.RequiresReauthorization);
    }

    [Fact]
    public async Task an_unconfigured_provider_reports_its_reason_rather_than_throwing()
    {
        var provider = new GraphMailProvider(ProviderKey, "Microsoft 365", "missing ClientSecret");

        var result = await provider.CheckConnectivityAsync(Credential);

        Assert.False(result.Success);
        Assert.Contains("missing ClientSecret", result.Error);
        Assert.False(provider.IsAvailable);
    }

    // ---- Search -----------------------------------------------------------------------------

    [Fact]
    public async Task search_follows_next_links_until_the_page_size_is_satisfied()
    {
        // Graph routinely returns short pages. Stopping at the first would make a caller that
        // pages on "was the page full?" terminate early and silently miss history.
        var client = new FakeGraphMailClient()
            .EnqueueSearch(Batch(next: "link-2", messages: Message("<1@x>")))
            .OnLink("link-2", Batch(next: "link-3", messages: Message("<2@x>")))
            .OnLink("link-3", Batch(messages: Message("<3@x>")));

        var page = await Provider(client).SearchAsync(Credential, new MailSearchQuery
        {
            ParticipantAddresses = new[] { "deal@customer.com" },
            PageSize = 3
        });

        Assert.Equal(3, page.Messages.Count);
        Assert.Null(page.NextPageCursor);
        Assert.False(page.HasMore);
    }

    [Fact]
    public async Task search_stops_once_the_page_is_full_and_returns_a_cursor()
    {
        var client = new FakeGraphMailClient()
            .EnqueueSearch(Batch("link-2", null, Message("<1@x>"), Message("<2@x>")));

        var page = await Provider(client).SearchAsync(Credential, new MailSearchQuery
        {
            ParticipantAddresses = new[] { "deal@customer.com" },
            PageSize = 2
        });

        Assert.Equal(2, page.Messages.Count);
        Assert.Equal("link-2", page.NextPageCursor);
        Assert.True(page.HasMore);
    }

    [Fact]
    public async Task search_applies_date_bounds_client_side()
    {
        // Graph forbids combining $search with $filter on messages, so bounds are enforced here.
        var early = Message("<early@x>");
        early.SentDateTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var client = new FakeGraphMailClient().EnqueueSearch(Batch(null, null, early, Message("<late@x>")));

        var page = await Provider(client).SearchAsync(Credential, new MailSearchQuery
        {
            ParticipantAddresses = new[] { "deal@customer.com" },
            SinceUtc = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            PageSize = 10
        });

        Assert.Equal("<late@x>", Assert.Single(page.Messages).InternetMessageId);
    }

    [Fact]
    public async Task search_refuses_an_empty_participant_list()
    {
        // An unfiltered mailbox query is exactly what "do not mirror the mailbox" forbids.
        await Assert.ThrowsAsync<MailProviderException>(
            () => Provider(new FakeGraphMailClient()).SearchAsync(Credential, new MailSearchQuery
            {
                ParticipantAddresses = Array.Empty<string>()
            }));
    }

    [Fact]
    public async Task search_skips_messages_that_cannot_be_deduplicated()
    {
        var noId = Message("<ok@x>");
        noId.InternetMessageId = null;

        var client = new FakeGraphMailClient().EnqueueSearch(Batch(null, null, noId, Message("<ok@x>")));

        var page = await Provider(client).SearchAsync(Credential, new MailSearchQuery
        {
            ParticipantAddresses = new[] { "deal@customer.com" },
            PageSize = 10
        });

        Assert.Single(page.Messages);
    }

    // ---- Incremental sync -------------------------------------------------------------------

    [Fact]
    public async Task first_sync_establishes_a_watermark_without_returning_history()
    {
        // Connecting a mailbox must not re-crawl it. History is backfill's job.
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(delta: "delta://inbox/1"))
            .OnStart("sentitems", Batch(delta: "delta://sent/1"));

        var provider = Provider(client);

        var first = await provider.ListSinceAsync(Credential, MailWatermark.None);
        Assert.Empty(first.Messages);
        Assert.Null(first.Watermark);
        Assert.NotNull(first.NextPageCursor);

        var second = await provider.ListSinceAsync(Credential, MailWatermark.None, first.NextPageCursor);
        Assert.Empty(second.Messages);
        Assert.NotNull(second.Watermark);

        Assert.Contains("Start:inbox", client.Calls);
        Assert.Contains("Start:sentitems", client.Calls);
    }

    [Fact]
    public async Task sync_covers_both_received_and_sent_mail()
    {
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(delta: "delta://inbox/1", messages: Message("<in@x>")))
            .OnStart("sentitems", Batch(delta: "delta://sent/1", messages: Message("<out@x>")));

        var provider = Provider(client);

        var inbox = await provider.ListSinceAsync(Credential, MailWatermark.None);
        var sent = await provider.ListSinceAsync(Credential, MailWatermark.None, inbox.NextPageCursor);

        Assert.Equal("<in@x>", Assert.Single(inbox.Messages).InternetMessageId);
        Assert.Equal("<out@x>", Assert.Single(sent.Messages).InternetMessageId);
    }

    [Fact]
    public async Task watermark_is_withheld_until_both_folders_are_exhausted()
    {
        // Emitting it after the Inbox would mark the run complete and lose every sent message.
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(delta: "delta://inbox/1"))
            .OnStart("sentitems", Batch(delta: "delta://sent/1"));

        var provider = Provider(client);

        var afterInbox = await provider.ListSinceAsync(Credential, MailWatermark.None);
        Assert.Null(afterInbox.Watermark);

        var afterSent = await provider.ListSinceAsync(Credential, MailWatermark.None, afterInbox.NextPageCursor);
        Assert.NotNull(afterSent.Watermark);

        // Both folder links survive into the durable watermark, or the next run re-seeds one.
        var stored = GraphSyncCursor.Parse(afterSent.Watermark!.Cursor);
        Assert.Equal("delta://inbox/1", stored!.InboxDeltaLink);
        Assert.Equal("delta://sent/1", stored.SentDeltaLink);
    }

    [Fact]
    public async Task mid_run_pages_never_carry_a_watermark()
    {
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(next: "page-2", messages: Message("<1@x>")))
            .OnLink("page-2", Batch(delta: "delta://inbox/1", messages: Message("<2@x>")));

        var provider = Provider(client);

        var page1 = await provider.ListSinceAsync(Credential, MailWatermark.None);

        Assert.Null(page1.Watermark);
        Assert.True(page1.HasMore);
    }

    [Fact]
    public async Task a_stored_watermark_resumes_from_the_delta_links()
    {
        var watermark = MailWatermark.FromCursor(new GraphSyncCursor
        {
            InboxDeltaLink = "delta://inbox/1",
            SentDeltaLink = "delta://sent/1"
        }.Serialize());

        var client = new FakeGraphMailClient()
            .OnLink("delta://inbox/1", Batch(delta: "delta://inbox/2", messages: Message("<new@x>")));

        var page = await Provider(client).ListSinceAsync(Credential, watermark);

        Assert.Contains("Follow:delta://inbox/1", client.Calls);
        Assert.Equal("<new@x>", Assert.Single(page.Messages).InternetMessageId);
    }

    [Fact]
    public async Task an_expired_delta_link_reports_watermark_expired_rather_than_failing()
    {
        // Graph expires delta links after inactivity. This is expected, not an error, and the
        // caller recovers with a bounded window instead of a full re-crawl.
        var client = new ThrowingGraphMailClient(new GraphSyncStateExpiredException());

        var watermark = MailWatermark.FromCursor(
            new GraphSyncCursor { InboxDeltaLink = "delta://stale" }.Serialize());

        var page = await Provider(client).ListSinceAsync(Credential, watermark);

        Assert.True(page.WatermarkExpired);
        Assert.Empty(page.Messages);
        Assert.Null(page.Watermark);
    }

    [Fact]
    public async Task first_sync_starts_from_now_rather_than_walking_the_folder()
    {
        // An unfiltered start paged the whole Inbox, every run, and never reached Sent Items.
        var client = new FakeGraphMailClient();

        await Provider(client).ListSinceAsync(Credential, MailWatermark.None);

        var since = Assert.Single(client.StartSince);
        Assert.NotNull(since);
        Assert.InRange(since!.Value, DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow);
    }

    [Fact]
    public async Task a_timestamp_watermark_starts_a_delta_filtered_to_that_time()
    {
        // The recovery path and a reconnect both arrive here; the filtered start ends with a delta
        // link, so the timestamp scan is not repeated on later syncs.
        var since = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc);
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(delta: "delta://inbox/fresh", messages: Message("<recovered@x>")));

        var page = await Provider(client).ListSinceAsync(Credential, MailWatermark.FromTimestamp(since));

        Assert.Single(page.Messages);
        Assert.Equal(since, Assert.Single(client.StartSince));
        Assert.Equal("delta://inbox/fresh", GraphSyncCursor.Parse(page.NextPageCursor)!.InboxDeltaLink);
    }

    [Fact]
    public async Task a_refused_date_filter_falls_back_to_an_unfiltered_start()
    {
        var client = new FakeGraphMailClient
        {
            FilteredStartThrows = new MailProviderException("bad request",
                new Microsoft.Graph.Models.ODataErrors.ODataError { ResponseStatusCode = 400 })
        };

        var page = await Provider(client).ListSinceAsync(Credential, MailWatermark.None);

        Assert.Contains("Start:inbox:all", client.Calls);
        Assert.NotNull(page.NextPageCursor);
    }

    [Fact]
    public async Task every_mid_run_page_carries_a_checkpoint_that_resumes_where_it_stopped()
    {
        // A run cut short by its page budget used to start over from the same place.
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(next: "inbox-page-2", messages: Message("<1@x>")))
            .OnLink("inbox-page-2", Batch(delta: "delta://inbox/1", messages: Message("<2@x>")));

        var provider = Provider(client);
        var page1 = await provider.ListSinceAsync(Credential, MailWatermark.None);
        Assert.NotNull(page1.Checkpoint);

        // A later run, given only the saved checkpoint, continues with page 2.
        var resumed = await provider.ListSinceAsync(Credential, page1.Checkpoint!);

        Assert.Equal("<2@x>", Assert.Single(resumed.Messages).InternetMessageId);
        Assert.Contains("Follow:inbox-page-2", client.Calls);
        Assert.Single(client.StartSince);
    }

    [Fact]
    public async Task a_checkpoint_taken_after_the_inbox_resumes_in_sent_items()
    {
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(delta: "delta://inbox/1"))
            .OnStart("sentitems", Batch(delta: "delta://sent/1", messages: Message("<out@x>")));

        var provider = Provider(client);
        var afterInbox = await provider.ListSinceAsync(Credential, MailWatermark.None);

        var resumed = await provider.ListSinceAsync(Credential, afterInbox.Checkpoint!);

        Assert.Equal("<out@x>", Assert.Single(resumed.Messages).InternetMessageId);
        Assert.NotNull(resumed.Watermark);
        Assert.Equal("delta://inbox/1", GraphSyncCursor.Parse(resumed.Watermark!.Cursor)!.InboxDeltaLink);
    }

    [Fact]
    public async Task a_completed_watermark_starts_the_next_run_at_the_inbox()
    {
        var client = new FakeGraphMailClient()
            .OnStart("inbox", Batch(delta: "delta://inbox/1"))
            .OnStart("sentitems", Batch(delta: "delta://sent/1"))
            .OnLink("delta://inbox/1", Batch(delta: "delta://inbox/2"));

        var provider = Provider(client);
        var first = await provider.ListSinceAsync(Credential, MailWatermark.None);
        var done = await provider.ListSinceAsync(Credential, MailWatermark.None, first.NextPageCursor);

        await provider.ListSinceAsync(Credential, done.Watermark!);

        Assert.Equal("Follow:delta://inbox/1", client.Calls[^1]);
    }

    [Fact]
    public async Task a_round_trip_that_ends_without_a_delta_link_fails_instead_of_looping()
    {
        var client = new FakeGraphMailClient().OnStart("inbox", Batch());

        await Assert.ThrowsAsync<MailProviderException>(
            () => Provider(client).ListSinceAsync(Credential, MailWatermark.None));
    }

    [Fact]
    public async Task a_corrupt_cursor_restarts_from_the_watermark_instead_of_failing()
    {
        // A mailbox that can never sync again is worse than one that repeats a little work.
        var client = new FakeGraphMailClient().OnStart("inbox", Batch(delta: "delta://inbox/1"));

        var page = await Provider(client).ListSinceAsync(Credential, MailWatermark.None, "not-json");

        Assert.Contains("Start:inbox", client.Calls);
        Assert.NotNull(page.NextPageCursor);
    }

    // ---- Single fetch -----------------------------------------------------------------------

    [Fact]
    public async Task returns_null_when_a_message_has_been_deleted_since_it_was_listed()
    {
        var client = new FakeGraphMailClient { SingleMessage = null };

        Assert.Null(await Provider(client).GetMessageAsync(Credential, "AAMkAGI2"));
    }

    // ---- Subscriptions ----------------------------------------------------------------------

    [Fact]
    public async Task subscription_expiry_comes_from_the_response_not_the_request()
    {
        // Graph clamps to its own maximum, so trusting the requested value would schedule renewal
        // after the subscription had already died.
        var client = new FakeGraphMailClient();

        var subscription = await Provider(client).CreateSubscriptionAsync(Credential, new MailSubscriptionRequest
        {
            NotificationUrl = "https://example.test/hooks/mail",
            ClientState = "secret",
            RequestedExpiryUtc = DateTime.UtcNow.AddDays(30)
        });

        Assert.Equal("sub-1", subscription.SubscriptionId);
        Assert.True(subscription.ExpiresAtUtc < DateTime.UtcNow.AddDays(30));
    }

    [Fact]
    public async Task removing_a_subscription_tolerates_one_that_is_already_gone()
    {
        // Runs on the disconnect path; throwing would leave an account that cannot be disconnected.
        await Provider(new FakeGraphMailClient()).RemoveSubscriptionAsync(Credential, "sub-1");
    }

    private sealed class ThrowingGraphMailClient : FakeGraphMailClient
    {
        private readonly Exception exception;

        public ThrowingGraphMailClient(Exception exception) => this.exception = exception;

        public override Task<GraphMessageBatch> FollowLinkAsync(string accessToken, string link, CancellationToken cancellationToken)
            => Task.FromException<GraphMessageBatch>(exception);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
