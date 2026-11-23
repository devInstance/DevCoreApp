using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;

using DevInstance.DevCoreApp.Server.EmailProcessor.Core;

namespace DevInstance.DevCoreApp.Server.EmailProcessor.Ses.Core;

/// <summary>
/// Sends mail through the Amazon SES v2 HTTPS API (<c>SendEmail</c>, simple content).
/// No SMTP credentials: the client is authenticated by the AWS default credential chain.
/// </summary>
public class SesEmailProvider : IEmailProvider
{
    private const string Charset = "UTF-8";

    private readonly IAmazonSimpleEmailServiceV2 client;
    private readonly SesEmailOptions options;

    public SesEmailProvider(IAmazonSimpleEmailServiceV2 client, SesEmailOptions options)
    {
        this.client = client;
        this.options = options;
    }

    public async Task<EmailSendResult> SendAsync(IEmailMessage message, CancellationToken ct = default)
    {
        var request = new SendEmailRequest
        {
            FromEmailAddress = FormatAddress(message.From),
            Destination = new Destination
            {
                ToAddresses = message.To.Select(FormatAddress).ToList()
            },
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = message.Subject, Charset = Charset },
                    Body = message.IsHtml
                        ? new Body { Html = new Content { Data = message.Content, Charset = Charset } }
                        : new Body { Text = new Content { Data = message.Content, Charset = Charset } }
                }
            }
        };

        if (!string.IsNullOrWhiteSpace(options.ConfigurationSetName))
        {
            request.ConfigurationSetName = options.ConfigurationSetName;
        }

        try
        {
            var response = await client.SendEmailAsync(request, ct);
            return new EmailSendResult
            {
                Success = true,
                ProviderId = response.MessageId
            };
        }
        catch (AmazonSimpleEmailServiceV2Exception ex)
        {
            // SES rejected the request (MessageRejected, unverified identity, sandbox recipient,
            // paused sending, missing IAM permission, …). Report it as a provider failure so the
            // EmailLog keeps the SES error code; transport errors and cancellation still throw.
            // Throttling is retried by the SDK before it surfaces here.
            return new EmailSendResult
            {
                Success = false,
                ErrorMessage = $"SES {ex.ErrorCode ?? ex.GetType().Name}: {ex.Message}"
            };
        }
    }

    /// <summary>
    /// <c>Display Name &lt;address&gt;</c>. SES requires a non-ASCII display name as an RFC 2047
    /// encoded-word; an ASCII one is quoted so commas or other specials in it are safe.
    /// </summary>
    internal static string FormatAddress(EmailAddress address)
    {
        if (string.IsNullOrWhiteSpace(address.Name))
        {
            return address.Address;
        }

        var name = address.Name.Trim();
        var encoded = name.All(c => c >= 0x20 && c < 0x7F)
            ? "\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""
            : "=?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(name)) + "?=";

        return $"{encoded} <{address.Address}>";
    }
}
