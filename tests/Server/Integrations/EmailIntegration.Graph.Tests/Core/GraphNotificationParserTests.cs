// Copyright (c) DevInstance LLC. All rights reserved.

using Xunit;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;
using DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Tests.Core;

/// <summary>
/// Notification parsing and the validation handshake.
/// <para>
/// These run on an anonymous, internet-reachable endpoint, so hostile and malformed input is
/// ordinary traffic. Every case here must degrade quietly rather than throw.
/// </para>
/// </summary>
public class GraphNotificationParserTests
{
    private static IReadOnlyDictionary<string, string?> Query(params (string Key, string? Value)[] pairs)
        => pairs.ToDictionary(p => p.Key, p => p.Value);

    // ---- Validation handshake ----------------------------------------------------------------

    [Fact]
    public void echoes_the_validation_token()
    {
        var response = GraphNotificationParser.GetValidationResponse(Query(("validationToken", "abc123")));

        Assert.Equal("abc123", response);
    }

    [Fact]
    public void matches_the_validation_parameter_case_insensitively()
    {
        Assert.Equal("abc", GraphNotificationParser.GetValidationResponse(Query(("ValidationToken", "abc"))));
    }

    [Fact]
    public void returns_null_for_an_ordinary_notification_request()
    {
        Assert.Null(GraphNotificationParser.GetValidationResponse(Query(("something", "else"))));
        Assert.Null(GraphNotificationParser.GetValidationResponse(Query()));
    }

    [Fact]
    public void treats_an_empty_validation_token_as_absent()
    {
        // Echoing an empty body would signal success to the provider without proving anything.
        Assert.Null(GraphNotificationParser.GetValidationResponse(Query(("validationToken", ""))));
    }

    // ---- Notification parsing -----------------------------------------------------------------

    [Fact]
    public void parses_a_notification()
    {
        const string body = """
        {"value":[{"subscriptionId":"sub-1","clientState":"secret","changeType":"created",
                   "resourceData":{"id":"AAMkAGI2"}}]}
        """;

        var notification = Assert.Single(GraphNotificationParser.Parse(body));

        Assert.Equal("sub-1", notification.SubscriptionId);
        Assert.Equal("secret", notification.ClientState);
        Assert.Equal("created", notification.ChangeType);
        Assert.Equal("AAMkAGI2", notification.ProviderMessageId);
    }

    [Fact]
    public void parses_a_batch()
    {
        // Graph batches changes, so a single POST can carry several.
        const string body = """
        {"value":[
          {"subscriptionId":"sub-1","clientState":"s","resourceData":{"id":"m1"}},
          {"subscriptionId":"sub-2","clientState":"s","resourceData":{"id":"m2"}}]}
        """;

        Assert.Equal(2, GraphNotificationParser.Parse(body).Count);
    }

    [Fact]
    public void drops_entries_with_no_subscription_id()
    {
        // Without it there is no account to look up and therefore no way to authenticate the
        // notification at all.
        const string body = """{"value":[{"clientState":"secret","resourceData":{"id":"m1"}}]}""";

        Assert.Empty(GraphNotificationParser.Parse(body));
    }

    [Fact]
    public void keeps_an_entry_with_no_client_state_so_the_caller_can_reject_it()
    {
        // Parsing and authentication are separate concerns: dropping it here would look identical
        // to a malformed payload in the logs.
        const string body = """{"value":[{"subscriptionId":"sub-1","resourceData":{"id":"m1"}}]}""";

        var notification = Assert.Single(GraphNotificationParser.Parse(body));

        Assert.Null(notification.ClientState);
    }

    [Fact]
    public void tolerates_a_missing_resource_data_block()
    {
        const string body = """{"value":[{"subscriptionId":"sub-1","clientState":"s"}]}""";

        Assert.Null(Assert.Single(GraphNotificationParser.Parse(body)).ProviderMessageId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"value\":\"not-an-array\"}")]
    [InlineData("{\"value\":[\"not-an-object\"]}")]
    [InlineData("{\"unexpected\":true}")]
    [InlineData("null")]
    public void returns_empty_for_anything_unparseable_rather_than_throwing(string body)
    {
        // The endpoint is anonymous, so a throw here would be a trivially triggerable 500.
        Assert.Empty(GraphNotificationParser.Parse(body));
    }

    [Fact]
    public void ignores_unexpected_field_types_without_throwing()
    {
        const string body = """{"value":[{"subscriptionId":123,"clientState":{"nested":true}}]}""";

        Assert.Empty(GraphNotificationParser.Parse(body));
    }
}
