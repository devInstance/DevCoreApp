using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Api.Core.Controllers;
using DevInstance.DevCoreApp.Server.Services.Core.FeatureFlags;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Api;

public class RequireFeatureTests
{
    private static async Task<(bool Ran, IActionResult? Result)> RunAsync(bool enabled, params object[] metadata)
    {
        var flags = new Mock<IFeatureFlagService>();
        flags.Setup(f => f.IsEnabledAsync("Reports")).ReturnsAsync(enabled);
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(flags.Object).BuildServiceProvider() };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor { EndpointMetadata = [.. metadata] });
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), new object());
        var ran = false;
        await new RequireFeatureAttribute("Reports").OnActionExecutionAsync(context, () =>
        {
            ran = true;
            return Task.FromResult(new ActionExecutedContext(action, [], new object()));
        });
        return (ran, context.Result);
    }

    [Fact]
    public async Task Runs_the_action_when_the_flag_is_on() => Assert.True((await RunAsync(true)).Ran);

    [Fact]
    public async Task Answers_404_when_the_flag_is_off()
    {
        var (ran, result) = await RunAsync(false);
        Assert.False(ran);
        Assert.Equal((int)HttpStatusCode.NotFound, Assert.IsType<NotFoundObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task Does_not_gate_anonymous_actions() => Assert.True((await RunAsync(false, new AllowAnonymousAttribute())).Ran);
}
