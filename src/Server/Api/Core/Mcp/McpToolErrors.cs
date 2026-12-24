using DevInstance.WebServiceToolkit.Controllers;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp;

/// <summary>
/// Turns an exception thrown by a tool into the error result an MCP client sees.
///
/// Application exceptions go through the same mapping as <c>/api</c>
/// (<see cref="ControllerUtils.ToWebServiceError"/>, which <c>ApiExceptionHandler</c> uses too), so
/// a <c>RecordNotFoundException</c> reads "not found" whether it was reached through REST or MCP.
/// Anything that maps to 5xx is reported with a fixed message and the correlation id only — never
/// the exception message, its type or a stack trace, which stay in the server log.
/// </summary>
public static class McpToolErrors
{
    public const string UnexpectedMessage = "The tool failed because of an unexpected server error.";
    public const string AuthenticationRequiredMessage = "Authentication is required to call this tool.";

    /// <summary>What the invocation log records about a failure (no payloads, no messages).</summary>
    public readonly record struct Classification(string Kind, bool IsUnexpected);

    /// <summary>
    /// Builds the error result for <paramref name="exception"/>. Returns <c>null</c> for an
    /// exception the SDK must answer itself as a JSON-RPC protocol error (unknown tool, malformed
    /// arguments): those are <see cref="McpProtocolException"/>s and are rethrown by the caller.
    /// </summary>
    public static (CallToolResult Result, Classification Classification)? ToResult(Exception exception, string? correlationId)
    {
        switch (exception)
        {
            case McpProtocolException:
                return null;

            // The SDK's designated "safe to show" exception — thrown by a tool or another filter
            // (the authorization filters) with a message meant for the client.
            case McpException mcp:
                return (Error(mcp.Message), new Classification("McpError", false));
        }

        var (statusCode, error) = ControllerUtils.ToWebServiceError(exception, includeUnhandledMessage: false);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            var message = string.IsNullOrEmpty(correlationId)
                ? UnexpectedMessage
                : $"{UnexpectedMessage} Reference: {correlationId}.";
            return (Error(message), new Classification($"Http{statusCode}", true));
        }

        var text = statusCode switch
        {
            StatusCodes.Status401Unauthorized => AuthenticationRequiredMessage,
            StatusCodes.Status403Forbidden => string.IsNullOrWhiteSpace(error.Message)
                ? "You are not allowed to perform this operation."
                : error.Message,
            _ => string.IsNullOrEmpty(error.PropertyName)
                ? error.Message ?? "The operation failed."
                : $"{error.PropertyName}: {error.Message}"
        };

        return (Error(text), new Classification($"Http{statusCode}", false));
    }

    public static CallToolResult Error(string message) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = message }]
    };
}
