// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.Graph.Models.ODataErrors;
using Xunit;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Tests.Core;

/// <summary>
/// Sending as the connected mailbox: the payload posted to sendMail, the Sent Items read-back that
/// confirms the caller's Message-ID survived, and — above all — that nothing after a successful
/// send ever throws or retries, because either would invite sending the message twice.
/// </summary>
public class GraphMailSendTests
{
    private const string ProviderKey = "microsoft";
    private const string MessageId = "<abc123@contoso.com>";

    private static readonly MailCredential Credential = new() { AccessToken = "token" };

    private static GraphMailProvider Provider(FakeGraphMailClient client, List<TimeSpan>? waits = null)
    {
        var settings = GraphMailSettings.TryCreate(new MailProviderOptions
        {
            Key = ProviderKey,
            Type = "MicrosoftGraph",
            ClientId = "client",
            ClientSecret = "secret"
        }, out var error);

        Assert.Null(error);

        return new GraphMailProvider(
            ProviderKey, "Microsoft 365", settings!,
            new GraphTokenClient(settings!, new StubHttpClientFactory()), client,
            delay: (d, _) =>
            {
                waits?.Add(d);
                return Task.CompletedTask;
            });
    }

    private static MailOutgoingMessage Outgoing(params MailAddress[] to) => new()
    {
        To = to.Length > 0 ? to : new[] { new MailAddress("jane@customer.com", "Jane Doe") },
        Subject = "Following up",
        BodyText = "Hi Jane,\n\nThanks for your time today.",
        InternetMessageId = MessageId
    };

    private static GraphModels.Message SentCopy() => new()
    {
        Id = "AAMk-sent-1",
        InternetMessageId = MessageId,
        ConversationId = "conv-1",
        WebLink = "https://outlook.office365.com/owa/?ItemID=AAMk-sent-1",
        SentDateTime = new DateTimeOffset(2026, 10, 7, 15, 30, 0, TimeSpan.Zero),
        From = new GraphModels.Recipient
        {
            EmailAddress = new GraphModels.EmailAddress { Address = "rep@contoso.com" }
        }
    };

    [Fact]
    public void declares_send()
    {
        Assert.True(Provider(new FakeGraphMailClient()).Capabilities.HasFlag(MailProviderCapabilities.Send));
    }

    [Fact]
    public async Task posts_a_plain_text_message_under_the_callers_message_id()
    {
        var client = new FakeGraphMailClient();
        client.SentCopyLookups.Enqueue(SentCopy());

        await Provider(client).SendAsync(Credential, Outgoing());

        var sent = Assert.Single(client.SentMessages);
        Assert.Equal(MessageId, sent.InternetMessageId);
        Assert.Equal("Following up", sent.Subject);
        Assert.Equal(GraphModels.BodyType.Text, sent.Body!.ContentType);
        Assert.Equal("Hi Jane,\n\nThanks for your time today.", sent.Body.Content);

        var to = Assert.Single(sent.ToRecipients!);
        Assert.Equal("jane@customer.com", to.EmailAddress!.Address);
        Assert.Equal("Jane Doe", to.EmailAddress.Name);
        Assert.Empty(sent.CcRecipients!);
    }

    [Fact]
    public async Task posts_an_html_body_when_one_is_given()
    {
        var client = new FakeGraphMailClient();
        client.SentCopyLookups.Enqueue(SentCopy());

        await Provider(client).SendAsync(Credential, new MailOutgoingMessage
        {
            To = new[] { new MailAddress("jane@customer.com", "Jane Doe") },
            Subject = "Happy Thanksgiving",
            BodyText = "Hi Jane",
            BodyHtml = "<p>Hi <b>Jane</b></p>",
            InternetMessageId = MessageId
        });

        var sent = Assert.Single(client.SentMessages);
        Assert.Equal(GraphModels.BodyType.Html, sent.Body!.ContentType);
        Assert.Equal("<p>Hi <b>Jane</b></p>", sent.Body.Content);
    }

    [Fact]
    public async Task a_blank_html_body_falls_back_to_text()
    {
        var client = new FakeGraphMailClient();
        client.SentCopyLookups.Enqueue(SentCopy());

        await Provider(client).SendAsync(Credential, new MailOutgoingMessage
        {
            To = new[] { new MailAddress("jane@customer.com") },
            Subject = "s",
            BodyText = "plain",
            BodyHtml = "  ",
            InternetMessageId = MessageId
        });

        var sent = Assert.Single(client.SentMessages);
        Assert.Equal(GraphModels.BodyType.Text, sent.Body!.ContentType);
        Assert.Equal("plain", sent.Body.Content);
    }

    [Fact]
    public async Task confirms_the_send_from_the_sent_items_copy()
    {
        var client = new FakeGraphMailClient();
        client.SentCopyLookups.Enqueue(null);        // Sent Items not updated yet
        client.SentCopyLookups.Enqueue(SentCopy());

        var result = await Provider(client).SendAsync(Credential, Outgoing());

        Assert.True(result.IsConfirmed);
        Assert.Equal(MessageId, result.InternetMessageId);
        Assert.Equal("AAMk-sent-1", result.ProviderMessageId);
        Assert.Equal("conv-1", result.ThreadId);
        Assert.NotNull(result.WebLink);
        Assert.Equal(new DateTime(2026, 10, 7, 15, 30, 0, DateTimeKind.Utc), result.SentAtUtc);
        Assert.Equal(2, client.Calls.Count(c => c.StartsWith("FindSent:")));
    }

    [Fact]
    public async Task an_unfound_copy_is_unconfirmed_not_a_failure()
    {
        // The message has gone. Graph either has not saved the copy yet or replaced our id — in
        // neither case may the caller be told the send failed.
        var client = new FakeGraphMailClient();
        var waits = new List<TimeSpan>();

        var result = await Provider(client, waits).SendAsync(Credential, Outgoing());

        Assert.False(result.IsConfirmed);
        Assert.Equal(MessageId, result.InternetMessageId);
        Assert.Null(result.ProviderMessageId);
        Assert.Equal(DateTimeKind.Utc, result.SentAtUtc.Kind);
        Assert.Equal(GraphMailProvider.SentCopyLookupDelays, waits);
        Assert.Single(client.SentMessages);
    }

    [Fact]
    public async Task a_failing_lookup_is_unconfirmed_not_a_failure()
    {
        var client = new FakeGraphMailClient
        {
            FindSentThrows = new MailProviderException("Graph is having a bad day")
        };

        var result = await Provider(client).SendAsync(Credential, Outgoing());

        Assert.False(result.IsConfirmed);
        Assert.Single(client.SentMessages);
    }

    [Fact]
    public async Task an_interrupted_send_reports_an_unknown_outcome()
    {
        var client = new FakeGraphMailClient { SendThrows = new HttpRequestException("connection reset") };

        await Assert.ThrowsAsync<MailSendOutcomeUnknownException>(
            () => Provider(client).SendAsync(Credential, Outgoing()));

        Assert.DoesNotContain(client.Calls, c => c.StartsWith("FindSent:"));
    }

    [Fact]
    public async Task a_missing_send_grant_asks_for_reconnection()
    {
        var client = new FakeGraphMailClient
        {
            SendThrows = new MailAuthorizationRequiredException("Microsoft Graph rejected the credential")
        };

        await Assert.ThrowsAsync<MailAuthorizationRequiredException>(
            () => Provider(client).SendAsync(Credential, Outgoing()));
    }

    [Fact]
    public async Task refuses_a_message_without_recipients_before_calling_graph()
    {
        var client = new FakeGraphMailClient();
        var message = new MailOutgoingMessage
        {
            To = Array.Empty<MailAddress>(),
            Subject = "s",
            BodyText = "b",
            InternetMessageId = MessageId
        };

        await Assert.ThrowsAsync<MailProviderException>(() => Provider(client).SendAsync(Credential, message));
        Assert.Empty(client.SentMessages);
    }

    [Fact]
    public void new_message_ids_are_unique_and_carry_the_senders_domain()
    {
        var first = MailOutgoingMessage.NewInternetMessageId("Rep@Contoso.com");
        var second = MailOutgoingMessage.NewInternetMessageId("rep@contoso.com");

        Assert.StartsWith("<", first);
        Assert.EndsWith("@contoso.com>", first);
        Assert.NotEqual(first, second);
    }

    // ---- Retry policy: a send is never repeated on a server fault ---------------------------

    private static ODataError Status(int code) => new() { ResponseStatusCode = code };

    [Fact]
    public async Task a_server_fault_on_a_send_is_not_retried()
    {
        var attempts = 0;
        var policy = new GraphRetryPolicy(delay: (_, _) => Task.CompletedTask);

        await Assert.ThrowsAsync<MailSendOutcomeUnknownException>(() => policy.ExecuteAsync(_ =>
        {
            attempts++;
            throw Status(503);
        }, CancellationToken.None, idempotent: false));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task throttling_on_a_send_is_retried()
    {
        // 429 means Graph refused the request without acting on it, so repeating it is safe.
        var attempts = 0;
        var policy = new GraphRetryPolicy(delay: (_, _) => Task.CompletedTask);

        await policy.ExecuteAsync(_ =>
        {
            if (++attempts < 3)
            {
                throw Status(429);
            }

            return Task.CompletedTask;
        }, CancellationToken.None, idempotent: false);

        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task a_server_fault_on_a_read_is_still_retried()
    {
        var attempts = 0;
        var policy = new GraphRetryPolicy(delay: (_, _) => Task.CompletedTask);

        await policy.ExecuteAsync(_ =>
        {
            if (++attempts < 2)
            {
                throw Status(503);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(2, attempts);
    }

    // ---- Consent ----------------------------------------------------------------------------

    [Fact]
    public void default_scopes_request_mail_send()
    {
        Assert.Contains("https://graph.microsoft.com/Mail.Send", GraphMailSettings.DefaultScopes);
    }

    [Fact]
    public void a_configured_scope_list_that_predates_sending_still_requests_it()
    {
        var settings = GraphMailSettings.TryCreate(new MailProviderOptions
        {
            Key = ProviderKey,
            Type = "MicrosoftGraph",
            ClientId = "client",
            ClientSecret = "secret",
            Scopes = { "offline_access", "https://graph.microsoft.com/Mail.Read" }
        }, out _);

        Assert.Contains("https://graph.microsoft.com/Mail.Send", settings!.Scopes);
        Assert.Contains("https://graph.microsoft.com/Calendars.Read", settings.Scopes);
    }

    [Fact]
    public void a_configured_short_form_send_scope_is_not_requested_twice()
    {
        var settings = GraphMailSettings.TryCreate(new MailProviderOptions
        {
            Key = ProviderKey,
            Type = "MicrosoftGraph",
            ClientId = "client",
            ClientSecret = "secret",
            Scopes = { "offline_access", "Mail.Read", "Mail.Send" }
        }, out _);

        Assert.Single(settings!.Scopes, s => s.Contains("Mail.Send", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
