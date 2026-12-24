// Copyright (c) DevInstance LLC. All rights reserved.

using System.Text.Json;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Reads Microsoft Graph change-notification payloads.
/// <para>
/// Separate and internal so the parsing can be tested directly, and so no Graph wire format leaks
/// past the adapter — the endpoint receiving these lives in the web host and only ever sees
/// <see cref="MailNotification"/>.
/// </para>
/// </summary>
internal static class GraphNotificationParser
{
    /// <summary>Graph's validation handshake query parameter.</summary>
    internal const string ValidationTokenParameter = "validationToken";

    /// <summary>
    /// Graph POSTs <c>?validationToken=...</c> when a subscription is created and expects the raw
    /// token echoed back as <c>text/plain</c> within 10 seconds.
    /// </summary>
    public static string? GetValidationResponse(IReadOnlyDictionary<string, string?> queryParameters)
    {
        if (queryParameters is null)
        {
            return null;
        }

        foreach (var pair in queryParameters)
        {
            if (string.Equals(pair.Key, ValidationTokenParameter, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(pair.Value))
            {
                return pair.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Parses <c>{"value":[{subscriptionId, clientState, changeType, resourceData:{id}}]}</c>.
    /// <para>
    /// Returns empty for anything unparseable rather than throwing. This runs on an anonymous
    /// endpoint, so malformed bodies are ordinary traffic, not exceptional.
    /// </para>
    /// </summary>
    public static IReadOnlyList<MailNotification> Parse(string requestBody)
    {
        if (string.IsNullOrWhiteSpace(requestBody))
        {
            return Array.Empty<MailNotification>();
        }

        try
        {
            using var document = JsonDocument.Parse(requestBody);

            // The root kind must be checked before TryGetProperty: on an array or null root that
            // method throws InvalidOperationException rather than returning false, which on an
            // anonymous endpoint would be a trivially triggerable 500.
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("value", out var value)
                || value.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<MailNotification>();
            }

            var notifications = new List<MailNotification>(value.GetArrayLength());

            foreach (var entry in value.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var subscriptionId = ReadString(entry, "subscriptionId");

                // Without a subscription id there is no way to find the account, and therefore no
                // way to authenticate the notification at all.
                if (string.IsNullOrEmpty(subscriptionId))
                {
                    continue;
                }

                string? messageId = null;
                if (entry.TryGetProperty("resourceData", out var resourceData)
                    && resourceData.ValueKind == JsonValueKind.Object)
                {
                    messageId = ReadString(resourceData, "id");
                }

                notifications.Add(new MailNotification
                {
                    SubscriptionId = subscriptionId!,
                    ClientState = ReadString(entry, "clientState"),
                    ChangeType = ReadString(entry, "changeType"),
                    ProviderMessageId = messageId
                });
            }

            return notifications;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            // Broad on purpose. The port promises this never throws, and the caller is an
            // unauthenticated endpoint reachable by anyone, so malformed and hostile bodies are
            // ordinary traffic rather than exceptional conditions.
            return Array.Empty<MailNotification>();
        }
    }

    private static string? ReadString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
