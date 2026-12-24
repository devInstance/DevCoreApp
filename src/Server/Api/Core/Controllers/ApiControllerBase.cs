using DevInstance.BlazorToolkit.Services;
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
/// BlazorToolkit reads as <c>ServiceActionError</c>. Thrown exceptions are mapped by
/// <c>HandleWebRequestAsync</c>; a returned failed <see cref="ServiceActionResult{T}"/> is turned
/// into the equivalent exception by <see cref="Unwrap{T}"/>.</item>
/// </list>
/// </summary>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    /// Runs one service call and converts its result to the API wire contract.
    /// </summary>
    protected Task<ActionResult<T>> HandleServiceAsync<T>(Func<Task<ServiceActionResult<T>>> serviceCall)
    {
        return this.HandleWebRequestAsync<T>(async () => Ok(Unwrap(await serviceCall())), CreateLog());
    }

    /// <summary>
    /// Synchronous counterpart of <see cref="HandleServiceAsync{T}"/> for service methods that
    /// do not return a task.
    /// </summary>
    protected ActionResult<T> HandleService<T>(Func<ServiceActionResult<T>> serviceCall)
    {
        return this.HandleWebRequest<T>(() => Ok(Unwrap(serviceCall())), CreateLog());
    }

    /// <summary>
    /// <c>HandleWebRequest*</c> catches the exception itself, so it never reaches
    /// <c>ApiExceptionHandler</c>; without a logger here an unexpected 500 leaves no trace in the log.
    /// </summary>
    private IScopeLog? CreateLog()
    {
        return HttpContext?.RequestServices.GetService<IScopeManager>()?.CreateLogger(this);
    }

    /// <summary>The result, or the exception for its HTTP status; see <see cref="ServiceActionResultExtensions"/>.</summary>
    protected static T Unwrap<T>(ServiceActionResult<T> result) => result.GetResultOrThrow();
}
