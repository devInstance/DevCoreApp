// Copyright (c) DevInstance LLC. All rights reserved.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Converts Graph message resources into the port's normalized model.
/// <para>
/// This is where the vendor boundary is actually enforced: <see cref="GraphModels.Message"/> goes
/// in, <see cref="MailMessage"/> comes out, and nothing downstream ever sees a Graph type.
/// </para>
/// </summary>
internal static partial class GraphMessageMapper
{
    /// <summary>
    /// Maps a Graph message, or returns null when it cannot be represented.
    /// <para>
    /// Null means "skip this one", not "fail the sync". The only hard requirement is
    /// <c>internetMessageId</c>, which is the deduplication key — a message without it cannot be
    /// stored safely, because a later sync would have no way to recognise it as the same message
    /// and would record it a second time. Drafts and some calendar-generated items lack it.
    /// </para>
    /// </summary>
    public static MailMessage? Map(GraphModels.Message message, string providerKey)
    {
        var internetMessageId = message.InternetMessageId?.Trim();
        if (string.IsNullOrEmpty(internetMessageId))
        {
            return null;
        }

        return new MailMessage
        {
            ProviderKey = providerKey,
            InternetMessageId = internetMessageId,
            ProviderMessageId = message.Id,

            // Graph's conversationId. Opaque and scoped to this tenant/mailbox — the port
            // forbids comparing it against another provider's thread id.
            ThreadId = message.ConversationId,

            Subject = message.Subject,
            BodyPreview = Normalize(message.BodyPreview),
            BodyText = ExtractBodyText(message.Body),

            From = MapAddress(message.From ?? message.Sender),
            To = MapAddresses(message.ToRecipients),
            Cc = MapAddresses(message.CcRecipients),

            SentAtUtc = ToUtc(message.SentDateTime),

            // Sent mail has no receivedDateTime in some responses; falling back to sentDateTime
            // keeps the timeline ordered rather than dropping such messages to DateTime.MinValue.
            ReceivedAtUtc = message.ReceivedDateTime is not null
                ? ToUtc(message.ReceivedDateTime)
                : ToUtc(message.SentDateTime),

            HasAttachments = message.HasAttachments ?? false,
            WebLink = message.WebLink
        };
    }

    /// <summary>
    /// Always UTC with <c>Kind = Utc</c>. Graph returns <see cref="DateTimeOffset"/>; converting
    /// via <see cref="DateTimeOffset.UtcDateTime"/> preserves the instant regardless of the offset
    /// Graph chose to express it in. Postgres rejects a non-UTC kind on a
    /// <c>timestamp with time zone</c> column, so this must not be left to chance.
    /// </summary>
    internal static DateTime ToUtc(DateTimeOffset? value)
        => value?.UtcDateTime ?? DateTime.SpecifyKind(default, DateTimeKind.Utc);

    internal static MailAddress? MapAddress(GraphModels.Recipient? recipient)
    {
        var address = recipient?.EmailAddress?.Address?.Trim();
        return string.IsNullOrEmpty(address)
            ? null
            : new MailAddress(address, recipient?.EmailAddress?.Name);
    }

    internal static IReadOnlyList<MailAddress> MapAddresses(List<GraphModels.Recipient>? recipients)
    {
        if (recipients is null || recipients.Count == 0)
        {
            return Array.Empty<MailAddress>();
        }

        var mapped = new List<MailAddress>(recipients.Count);
        foreach (var recipient in recipients)
        {
            var address = MapAddress(recipient);
            if (address is not null)
            {
                mapped.Add(address);
            }
        }

        return mapped;
    }

    /// <summary>
    /// Returns the body as plain text.
    /// <para>
    /// The client asks Graph for a text body via the <c>Prefer: outlook.body-content-type="text"</c>
    /// header, so this normally just passes the content through. The HTML path is a fallback for
    /// when Graph ignores the preference, which it does for some message types.
    /// </para>
    /// </summary>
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
    /// Minimal HTML-to-text reduction: drop non-content elements wholesale, turn block-level tags
    /// into line breaks, strip what remains, then decode entities.
    /// <para>
    /// Deliberately not a full HTML parser. This feeds AI summarisation and full-text search, both
    /// of which want readable prose rather than fidelity, and pulling in an HTML library for the
    /// fallback path of one adapter is not a trade worth making.
    /// </para>
    /// </summary>
    internal static string HtmlToText(string html)
    {
        // Script and style hold no readable content but plenty of text nodes that would otherwise
        // survive tag stripping and pollute the body.
        var text = ScriptOrStyleRegex().Replace(html, " ");

        text = BreakRegex().Replace(text, "\n");
        text = BlockCloseRegex().Replace(text, "\n");
        text = TagRegex().Replace(text, string.Empty);

        text = WebUtility.HtmlDecode(text);

        // Collapse the whitespace that tag removal leaves behind, while keeping paragraph breaks.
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

        // Graph bodies routinely carry a zero-width or non-breaking space that survives Trim and
        // then shows up as a stray glyph wherever the text is displayed.
        var cleaned = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            cleaned.Append(ch switch
            {
                ' ' or '​' or '‌' or '‍' or '﻿' => ' ',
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
