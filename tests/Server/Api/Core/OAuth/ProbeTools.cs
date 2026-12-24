#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Api.Core.Identity;
using DevInstance.DevCoreApp.Server.Api.Core.Mcp;
using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Postgres.Data;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Tools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using ModelContextProtocol.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace DevInstance.DevCoreApp.Server.Tests.Core.OAuth;

/// <summary>What a tool call sees of its caller: the principal and the request's data scope.</summary>
[McpServerToolType]
[Authorize]
public sealed class ProbeTools
{
    public sealed record ProbeResult(string UserId, string Method, string? Primary, List<string> Visible);

    [McpServerTool(Name = "probe")]
    public static ProbeResult Probe(IHttpContextAccessor http, IOperationContext operation)
    {
        var user = http.HttpContext!.User;
        return new ProbeResult(
            user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "",
            user.FindFirst(System.Security.Claims.ClaimTypes.AuthenticationMethod)?.Value ?? "",
            operation.PrimaryOrganizationId?.ToString(),
            operation.VisibleOrganizationIds.Select(id => id.ToString()).ToList());
    }
}
