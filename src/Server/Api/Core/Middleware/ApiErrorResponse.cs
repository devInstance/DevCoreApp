using System.Text.Json.Serialization;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.WebServiceToolkit.Controllers;

namespace DevInstance.DevCoreApp.Server.Api.Core.Middleware;

/// <summary>
/// Error body of every <c>/api</c> exception: the WebServiceToolkit
/// <see cref="WebServiceError"/> shape (which BlazorToolkit clients read as <c>ServiceActionError</c>)
/// plus the request's correlation id, so a client-reported error can be joined to the server log.
/// </summary>
public class ApiErrorResponse : WebServiceError
{
    public string? CorrelationId { get; set; }

    /// <summary>For the client to translate. Null when the message is English only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ErrorDetail[]? Details { get; set; }

    /// <summary>The one conversion of an exception to an error body, inside and outside a controller action.</summary>
    public static (int StatusCode, ApiErrorResponse Error) Create(Exception exception, HttpContext? httpContext)
    {
        var isDevelopment = httpContext?.RequestServices?.GetService<IHostEnvironment>()?.IsDevelopment() ?? false;
        var (statusCode, error) = ControllerUtils.ToWebServiceError(exception, isDevelopment);
        var details = exception.GetErrorDetails();
        if (details == null && error.Message == ControllerUtils.UnexpectedErrorMessage)
        {
            details = [new ErrorDetail { Code = ErrorCodes.Unexpected }];
        }

        return (statusCode, new ApiErrorResponse
        {
            ErrorType = error.ErrorType,
            Message = error.Message,
            PropertyName = error.PropertyName,
            CorrelationId = httpContext?.Items[CorrelationIdMiddleware.ItemKey] as string,
            Details = details
        });
    }
}
