using DevInstance.BlazorToolkit.Services;
using DevInstance.WebServiceToolkit.Exceptions;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>
/// The one translation from a failed <see cref="ServiceActionResult{T}"/> to the WebServiceToolkit
/// exception that names its HTTP status. Shared by every front door onto the service layer — the
/// <c>/api</c> controllers (<see cref="ApiControllerBase"/>) and the MCP tools
/// (<c>Core/Mcp</c>) — so a service failure means the same thing whichever way it was reached.
/// </summary>
public static class ServiceActionResultExtensions
{
    /// <summary>
    /// Returns the result of a successful call, or throws the WebServiceToolkit exception that
    /// maps a failed one to its HTTP status:
    /// not authorized → 403 (the caller already passed authentication to reach the action);
    /// validation error → 400 naming the property; general error → 422;
    /// unknown/exception → 500 with the message hidden outside Development.
    /// </summary>
    public static T GetResultOrThrow<T>(this ServiceActionResult<T> result)
    {
        if (result.Success)
        {
            return result.Result!;
        }

        if (!result.IsAuthorized)
        {
            throw new ForbiddenException();
        }

        var error = result.Errors?.FirstOrDefault();
        var message = error?.Message ?? "The operation failed.";

        throw error?.ErrorType switch
        {
            ServiceActionErrorType.Validation when !string.IsNullOrEmpty(error.PropertyName)
                => new BadRequestException(message, error.PropertyName),
            ServiceActionErrorType.Validation => new BadRequestException(message),
            ServiceActionErrorType.General => new UnprocessableEntityException(message),
            _ => new InvalidOperationException(message)
        };
    }
}
