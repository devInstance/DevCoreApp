// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Integrations.Email.Graph;
using Xunit;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Tests.Core;

/// <summary>
/// Mapping tests. Graph resources are plain classes, so these build them directly rather than
/// faking an HTTP pipeline — the mapper is a pure function and that is the whole point of keeping
/// it separate from the client.
/// </summary>
public class GraphMessageMapperTests
{
    private const string ProviderKey = "microsoft";

    private static GraphModels.Recipient Recipient(string address, string? name = null)
        => new() { EmailAddress = new GraphModels.EmailAddress { Address = address, Name = name } };

    private static GraphModels.Message ValidMessage() => new()
    {
        Id = "AAMkAGI2",
        InternetMessageId = "<abc123@contoso.com>",
        ConversationId = "AAQkAGI2",
        Subject = "Proposal follow-up",
        BodyPreview = "Thanks for the call",
        From = Recipient("rep@contoso.com", "Sales Rep"),
        ToRecipients = new List<GraphModels.Recipient> { Recipient("deal@customer.com", "A Deal") },
        CcRecipients = new List<GraphModels.Recipient> { Recipient("manager@contoso.com") },
        SentDateTime = new DateTimeOffset(2026, 7, 20, 14, 30, 0, TimeSpan.Zero),
        ReceivedDateTime = new DateTimeOffset(2026, 7, 20, 14, 31, 0, TimeSpan.Zero),
        HasAttachments = true,
        WebLink = "https://outlook.office365.com/owa/?ItemID=AAMkAGI2"
    };

    [Fact]
    public void maps_every_field_from_a_complete_message()
    {
        var mapped = GraphMessageMapper.Map(ValidMessage(), ProviderKey);

        Assert.NotNull(mapped);
        Assert.Equal(ProviderKey, mapped!.ProviderKey);
        Assert.Equal("<abc123@contoso.com>", mapped.InternetMessageId);
        Assert.Equal("AAMkAGI2", mapped.ProviderMessageId);
        Assert.Equal("AAQkAGI2", mapped.ThreadId);
        Assert.Equal("Proposal follow-up", mapped.Subject);
        Assert.Equal("Thanks for the call", mapped.BodyPreview);
        Assert.Equal("rep@contoso.com", mapped.From!.Address);
        Assert.Equal("Sales Rep", mapped.From.DisplayName);
        Assert.Equal("deal@customer.com", Assert.Single(mapped.To).Address);
        Assert.Equal("manager@contoso.com", Assert.Single(mapped.Cc).Address);
        Assert.True(mapped.HasAttachments);
        Assert.Equal("https://outlook.office365.com/owa/?ItemID=AAMkAGI2", mapped.WebLink);
    }

    [Fact]
    public void uses_graph_internet_message_id_as_the_dedup_key_not_the_graph_id()
    {
        // The Graph id is mailbox-scoped: the same message in two reps' mailboxes has two different
        // Graph ids but one Message-ID. Deduplicating on the wrong one records it twice.
        var mapped = GraphMessageMapper.Map(ValidMessage(), ProviderKey);

        Assert.Equal("<abc123@contoso.com>", mapped!.InternetMessageId);
        Assert.NotEqual(mapped.InternetMessageId, mapped.ProviderMessageId);
    }

    [Fact]
    public void skips_a_message_with_no_internet_message_id()
    {
        // Drafts and some generated items lack it. Storing one would mean the next sync could not
        // recognise it and would record a duplicate.
        var message = ValidMessage();
        message.InternetMessageId = null;

        Assert.Null(GraphMessageMapper.Map(message, ProviderKey));
    }

    [Fact]
    public void skips_a_message_whose_internet_message_id_is_blank()
    {
        var message = ValidMessage();
        message.InternetMessageId = "   ";

        Assert.Null(GraphMessageMapper.Map(message, ProviderKey));
    }

    [Fact]
    public void timestamps_come_back_as_utc_kind()
    {
        // Postgres rejects a non-UTC Kind on `timestamp with time zone`, so this is a storage
        // correctness requirement, not a stylistic one.
        var message = ValidMessage();
        message.SentDateTime = new DateTimeOffset(2026, 7, 20, 9, 0, 0, TimeSpan.FromHours(-5));

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Equal(DateTimeKind.Utc, mapped!.SentAtUtc.Kind);
        Assert.Equal(new DateTime(2026, 7, 20, 14, 0, 0, DateTimeKind.Utc), mapped.SentAtUtc);
    }

    [Fact]
    public void falls_back_to_sent_time_when_received_time_is_absent()
    {
        // Sent-folder items often omit receivedDateTime; defaulting would drop them to
        // DateTime.MinValue and scramble timeline ordering.
        var message = ValidMessage();
        message.ReceivedDateTime = null;

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Equal(mapped!.SentAtUtc, mapped.ReceivedAtUtc);
    }

    [Fact]
    public void falls_back_to_sender_when_from_is_absent()
    {
        var message = ValidMessage();
        message.From = null;
        message.Sender = Recipient("delegate@contoso.com");

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Equal("delegate@contoso.com", mapped!.From!.Address);
    }

    [Fact]
    public void tolerates_missing_recipient_collections()
    {
        var message = ValidMessage();
        message.ToRecipients = null;
        message.CcRecipients = null;

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Empty(mapped!.To);
        Assert.Empty(mapped.Cc);
    }

    [Fact]
    public void drops_recipients_with_no_address()
    {
        var message = ValidMessage();
        message.ToRecipients = new List<GraphModels.Recipient>
        {
            Recipient("real@customer.com"),
            new() { EmailAddress = new GraphModels.EmailAddress { Name = "No Address" } }
        };

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Equal("real@customer.com", Assert.Single(mapped!.To).Address);
    }

    [Fact]
    public void collection_responses_carry_a_preview_but_no_full_body()
    {
        // Collection selects omit `body` deliberately — fetching full bodies for a whole mailbox
        // would make every sync page enormous.
        var mapped = GraphMessageMapper.Map(ValidMessage(), ProviderKey);

        Assert.NotNull(mapped!.BodyPreview);
        Assert.Null(mapped.BodyText);
    }

    [Fact]
    public void plain_text_body_passes_through()
    {
        var message = ValidMessage();
        message.Body = new GraphModels.ItemBody
        {
            ContentType = GraphModels.BodyType.Text,
            Content = "Line one\nLine two"
        };

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Equal("Line one\nLine two", mapped!.BodyText);
    }

    [Fact]
    public void html_body_is_reduced_to_readable_text()
    {
        var message = ValidMessage();
        message.Body = new GraphModels.ItemBody
        {
            ContentType = GraphModels.BodyType.Html,
            Content = "<html><body><p>Hello <b>there</b></p><p>Second&nbsp;paragraph</p></body></html>"
        };

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Contains("Hello there", mapped!.BodyText);
        Assert.Contains("Second paragraph", mapped.BodyText);
        Assert.DoesNotContain("<", mapped.BodyText);
        Assert.DoesNotContain("&nbsp;", mapped.BodyText);
    }

    [Fact]
    public void script_and_style_content_is_removed_not_flattened_into_the_body()
    {
        var message = ValidMessage();
        message.Body = new GraphModels.ItemBody
        {
            ContentType = GraphModels.BodyType.Html,
            Content = "<html><head><style>.x{color:red}</style></head>" +
                      "<body><script>var secret=1;</script><p>Real content</p></body></html>"
        };

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Equal("Real content", mapped!.BodyText);
    }

    [Fact]
    public void empty_body_maps_to_null_rather_than_empty_string()
    {
        var message = ValidMessage();
        message.Body = new GraphModels.ItemBody
        {
            ContentType = GraphModels.BodyType.Text,
            Content = "   "
        };

        Assert.Null(GraphMessageMapper.Map(message, ProviderKey)!.BodyText);
    }

    [Fact]
    public void addresses_normalize_for_comparison()
    {
        // Contact matching compares SMTP addresses; comparing raw provider casing produces
        // false mismatches.
        var message = ValidMessage();
        message.From = Recipient("  Rep@Contoso.COM  ");

        var mapped = GraphMessageMapper.Map(message, ProviderKey);

        Assert.Equal("rep@contoso.com", mapped!.From!.Normalized);
    }

    [Fact]
    public void all_participants_covers_from_to_and_cc()
    {
        var mapped = GraphMessageMapper.Map(ValidMessage(), ProviderKey);

        var participants = mapped!.AllParticipants().Select(p => p.Address).ToArray();

        Assert.Equal(
            new[] { "rep@contoso.com", "deal@customer.com", "manager@contoso.com" },
            participants);
    }
}
