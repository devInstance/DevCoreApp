#nullable enable

using DevInstance.DevCoreApp.Server.Api.Core.Identity;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using Microsoft.AspNetCore.Http;
using Moq;
using System;
using System.Security.Claims;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Identity;

public sealed class HttpOperationContextTests
{
    [Fact]
    public void A_request_cannot_ask_for_system_scope()
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("IsSystemScope", "true"), new Claim("SystemScope", "true")], "Bearer"))
        };
        http.Request.Headers["X-System-Scope"] = "true";
        http.Request.QueryString = new QueryString("?isSystemScope=true");
        IOperationContext context = new HttpOperationContext(new HttpContextAccessor { HttpContext = http }, Mock.Of<IServiceProvider>());

        Assert.False(context.IsSystemScope);
        Assert.Empty(context.VisibleOrganizationIds);
    }

    /// <summary>The property is off by default; nothing but the unit-of-work wrapper may turn it on.</summary>
    [Fact]
    public void Only_the_unit_of_work_wrapper_declares_system_scope()
    {
        foreach (var assembly in new[] { typeof(HttpOperationContext).Assembly, typeof(DevInstance.DevCoreApp.Server.Services.BaseService).Assembly, typeof(IOperationContext).Assembly })
        {
            foreach (var type in assembly.GetTypes())
            {
                if (type.IsClass && typeof(IOperationContext).IsAssignableFrom(type) && type != typeof(SystemScopeOperationContext))
                    Assert.Null(type.GetProperty(nameof(IOperationContext.IsSystemScope)));
            }
        }
    }
}
