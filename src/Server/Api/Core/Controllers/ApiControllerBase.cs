using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Server.Api.Core.Middleware;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>
/// Base class for every <c>/api</c> controller. Controllers stay thin: each action makes exactly
/// one service call through <see cref="HandleServiceAsync{T}"/> and does no mapping or checks of
/// its own.
///
/// Wire contract (see docs/WasmMigrationPlan.md, D2):
/// <list type="bullet">
/// <item>Success → 200 with the bare <c>ServiceActionResult.Result</c> (no envelope) — what
/// BlazorToolkit's <c>IApiContext&lt;T&gt;</c> deserializes.</item>
/// <item>Failure → status code + WebServiceToolkit <see cref="WebServiceError"/> body, which
/// BlazorToolkit reads as <c>ServiceActionError</c>, plus codes the client translates
/// (<see cref="ApiErrorResponse"/>). Thrown exceptions are mapped here; a returned failed <see cref="ServiceActionResult{T}"/> is turned
/// into the equivalent exception by <see cref="Unwrap{T}"/>.</item>
/// </list>
/// </summary>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    /// Runs one service call and converts its result to the API wire contract.
    /// </summary>
    protected async Task<ActionResult<T>> HandleServiceAsync<T>(Func<Task<ServiceActionResult<T>>> serviceCall)
    {
        try
        {
            return Ok(Unwrap(await serviceCall()));
        }
        catch (Exception ex)
        {
            return ToErrorResult(ex);
        }
    }

    /// <summary>
    /// Synchronous counterpart of <see cref="HandleServiceAsync{T}"/> for service methods that
    /// do not return a task.
    /// </summary>
    protected ActionResult<T> HandleService<T>(Func<ServiceActionResult<T>> serviceCall)
    {
        try
        {
            return Ok(Unwrap(serviceCall()));
        }
        catch (Exception ex)
        {
            return ToErrorResult(ex);
        }
    }

    /// <summary>
    /// WebServiceToolkit's <c>HandleWebRequest*</c> with the error codes added. The exception never reaches
    /// <c>ApiExceptionHandler</c>, so it is logged here; otherwise an unexpected 500 leaves no trace.
    /// </summary>
    private ObjectResult ToErrorResult(Exception ex)
    {
        var (statusCode, error) = ApiErrorResponse.Create(ex, HttpContext);
        var log = HttpContext?.RequestServices.GetService<IScopeManager>()?.CreateLogger(this);
        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            log?.E(ex);
        }
        else
        {
            log?.I($"{ex.GetType().Name}: {ex.Message}");
        }

        return StatusCode(statusCode, error);
    }

    /// <summary>The result, or the exception for its HTTP status; see <see cref="ServiceActionResultExtensions"/>.</summary>
    protected static T Unwrap<T>(ServiceActionResult<T> result) => result.GetResultOrThrow();
}
