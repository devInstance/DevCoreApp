// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Services.Core.FeatureFlags;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>
/// Answers 404 — with the usual <c>WebServiceError</c> body — when the named feature flag is off for
/// the caller, as if the endpoints did not exist. Put it on a controller or an action.
/// <para>
/// Evaluated with <see cref="IFeatureFlagService"/> after authentication, so a flag scoped to an
/// organization or a user list applies. <b>Anonymous actions are not gated</b>: with no user or
/// organization only the global flag could be read, and those endpoints (OAuth callbacks, webhooks)
/// finish or feed work that an authenticated, gated endpoint started.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequireFeatureAttribute : Attribute, IAsyncActionFilter
{
    public RequireFeatureAttribute(string feature)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature);
        Feature = feature;
    }

    /// <summary>The feature flag's name.</summary>
    public string Feature { get; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            await next();
            return;
        }

        var flags = context.HttpContext.RequestServices.GetRequiredService<IFeatureFlagService>();
        if (!await flags.IsEnabledAsync(Feature))
        {
            // The WebServiceError shape (errorType 2 = General), so the client reads it like any other 404.
            context.Result = new NotFoundObjectResult(new
            {
                errorType = 2,
                message = $"The {Feature} feature is not enabled."
            });
            return;
        }

        await next();
    }
}
