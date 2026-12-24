// Copyright (c) DevInstance LLC. All rights reserved.

using GraphModels = Microsoft.Graph.Models;
using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

internal static partial class GraphMessageMapper
{
    /// <summary>
    /// The outbound direction: <see cref="MailOutgoingMessage"/> in, the Graph message to post to
    /// <c>sendMail</c> out.
    /// <para>
    /// <c>internetMessageId</c> is set from the caller's value. Graph documents the property as
    /// writable while a message is a draft, and a <c>sendMail</c> payload is one; whether Graph keeps
    /// it is what <see cref="MailSendResult.IsConfirmed"/> reports, by reading the Sent Items copy back.
    /// </para>
    /// <para>
    /// The body is HTML when <see cref="MailOutgoingMessage.BodyHtml"/> is set, plain text otherwise.
    /// </para>
    /// </summary>
    public static GraphModels.Message ToGraph(MailOutgoingMessage message) => new()
    {
        Subject = message.Subject,
        Body = string.IsNullOrWhiteSpace(message.BodyHtml)
            ? new GraphModels.ItemBody { ContentType = GraphModels.BodyType.Text, Content = message.BodyText }
            : new GraphModels.ItemBody { ContentType = GraphModels.BodyType.Html, Content = message.BodyHtml },
        ToRecipients = ToRecipients(message.To),
        CcRecipients = ToRecipients(message.Cc),
        InternetMessageId = message.InternetMessageId
    };

    private static List<GraphModels.Recipient> ToRecipients(IEnumerable<MailAddress> addresses)
        => addresses
            .Where(a => !string.IsNullOrWhiteSpace(a.Address))
            .Select(a => new GraphModels.Recipient
            {
                EmailAddress = new GraphModels.EmailAddress
                {
                    Address = a.Address.Trim(),
                    Name = string.IsNullOrWhiteSpace(a.DisplayName) ? null : a.DisplayName
                }
            })
            .ToList();
}
