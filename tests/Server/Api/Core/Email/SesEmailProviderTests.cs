#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.SimpleEmailV2;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Server.EmailProcessor.Ses.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Email;

/// <summary>
/// Drives <see cref="SesEmailProvider"/> through the real AWS SDK against a local stub of the
/// SES v2 <c>SendEmail</c> endpoint, so the assertions are on the JSON the SDK actually sends.
/// </summary>
public class SesEmailProviderTests : IAsyncLifetime
{
    private WebApplication stub = null!;
    private JsonDocument? lastRequest;
    private Func<HttpContext, Task> respond = WriteSuccess;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        stub = builder.Build();
        stub.MapPost("/v2/email/outbound-emails", async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            lastRequest = JsonDocument.Parse(await reader.ReadToEndAsync());
            await respond(context);
        });
        await stub.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        lastRequest?.Dispose();
        await stub.DisposeAsync();
    }

    private SesEmailProvider CreateProvider(SesEmailOptions? options = null)
    {
        var client = new AmazonSimpleEmailServiceV2Client(
            new BasicAWSCredentials("test", "test"),
            new AmazonSimpleEmailServiceV2Config
            {
                ServiceURL = stub.Urls.First(),
                AuthenticationRegion = "us-east-1",
                MaxErrorRetry = 0
            });
        return new SesEmailProvider(client, options ?? new SesEmailOptions());
    }

    private static TestMessage Message(string fromName = "DevCoreApp", bool isHtml = true) => new()
    {
        From = new EmailAddress { Name = fromName, Address = "noreply@example.com" },
        To = [new EmailAddress { Name = "Jane Doe", Address = "jane@example.com" }],
        Subject = "Confirm your email",
        IsHtml = isHtml,
        Content = isHtml ? "<p>Hello</p>" : "Hello"
    };

    [Fact]
    public async Task SendAsync_Html_SendsSimpleHtmlContentAndReturnsMessageId()
    {
        var result = await CreateProvider().SendAsync(Message(), TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.Equal("0100018f-test-message-id", result.ProviderId);

        var root = lastRequest!.RootElement;
        Assert.Equal("\"DevCoreApp\" <noreply@example.com>", root.GetProperty("FromEmailAddress").GetString());
        Assert.Equal("\"Jane Doe\" <jane@example.com>",
            root.GetProperty("Destination").GetProperty("ToAddresses")[0].GetString());

        var simple = root.GetProperty("Content").GetProperty("Simple");
        Assert.Equal("Confirm your email", simple.GetProperty("Subject").GetProperty("Data").GetString());
        Assert.Equal("<p>Hello</p>", simple.GetProperty("Body").GetProperty("Html").GetProperty("Data").GetString());
        Assert.False(simple.GetProperty("Body").TryGetProperty("Text", out _));
        Assert.False(root.TryGetProperty("ConfigurationSetName", out _));
    }

    [Fact]
    public async Task SendAsync_PlainText_UsesTextBodyAndConfigurationSet()
    {
        var provider = CreateProvider(new SesEmailOptions { ConfigurationSetName = "app-events" });

        var result = await provider.SendAsync(Message(isHtml: false), TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        var root = lastRequest!.RootElement;
        Assert.Equal("app-events", root.GetProperty("ConfigurationSetName").GetString());
        var body = root.GetProperty("Content").GetProperty("Simple").GetProperty("Body");
        Assert.Equal("Hello", body.GetProperty("Text").GetProperty("Data").GetString());
        Assert.False(body.TryGetProperty("Html", out _));
    }

    [Fact]
    public async Task SendAsync_NonAsciiDisplayName_IsRfc2047Encoded()
    {
        await CreateProvider().SendAsync(Message(fromName: "Юрій"), TestContext.Current.CancellationToken);

        var expected = "=?utf-8?B?" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("Юрій")) + "?= <noreply@example.com>";
        Assert.Equal(expected, lastRequest!.RootElement.GetProperty("FromEmailAddress").GetString());
    }

    [Fact]
    public async Task SendAsync_NoDisplayName_SendsBareAddress()
    {
        await CreateProvider().SendAsync(Message(fromName: ""), TestContext.Current.CancellationToken);

        Assert.Equal("noreply@example.com", lastRequest!.RootElement.GetProperty("FromEmailAddress").GetString());
    }

    [Fact]
    public async Task SendAsync_SesRejects_ReturnsFailureWithErrorCode()
    {
        respond = async context =>
        {
            context.Response.StatusCode = 400;
            context.Response.Headers["x-amzn-ErrorType"] = "MessageRejected";
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"message\":\"Email address is not verified.\"}");
        };

        var result = await CreateProvider().SendAsync(Message(), TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Null(result.ProviderId);
        Assert.Contains("MessageRejected", result.ErrorMessage);
        Assert.Contains("not verified", result.ErrorMessage);
    }

    private static async Task WriteSuccess(HttpContext context)
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync("{\"MessageId\":\"0100018f-test-message-id\"}");
    }

    private sealed class TestMessage : IEmailMessage
    {
        public EmailAddress From { get; init; } = new();
        public List<EmailAddress> To { get; init; } = [];
        public string Subject { get; init; } = string.Empty;
        public bool IsHtml { get; init; }
        public string Content { get; init; } = string.Empty;
    }
}
