using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>
/// Replaces the English message of a failed <c>/api</c> call by its translation, so that pages show
/// <c>Host.ErrorMessage</c> as before. Does nothing in English.
/// </summary>
public sealed class ErrorTranslationHandler : DelegatingHandler
{
    private readonly ErrorTranslator translator;

    public ErrorTranslationHandler(ErrorTranslator translator) => this.translator = translator;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException ex) when (translator.Translate(ErrorTranslator.Unreachable) is { } unreachable)
        {
            throw new HttpRequestException(unreachable, ex, ex.StatusCode);
        }

        if (!response.IsSuccessStatusCode && !ClientLanguage.IsEnglish)
        {
            await TranslateAsync(response, cancellationToken);
        }

        return response;
    }

    private async Task TranslateAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await ReadBodyAsync(response, cancellationToken);
        var message = body != null
            ? translator.Translate(ReadDetails(body))
            : response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout
                ? translator.Translate(ErrorTranslator.Unreachable)
                : null;
        if (message == null)
        {
            return;
        }

        body ??= new JsonObject();
        body["message"] = message;
        response.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
    }

    private static async Task<JsonObject?> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            // Buffered first: the caller reads the same content again.
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) as JsonObject;
        }
        catch (JsonException)
        {
            return null; // Empty, or a proxy's HTML page.
        }
    }

    private static ErrorDetail[]? ReadDetails(JsonObject body)
    {
        try
        {
            return body["details"].Deserialize<ErrorDetail[]>(JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
