using System.ComponentModel;
using DevInstance.DevCoreApp.Server.Api.Core.Controllers;
using DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Tools;

/// <summary>
/// The one tool Core contributes: who the AI client is acting as. Goes through
/// <see cref="ICurrentUserService"/> — the service behind <c>GET api/me</c> — so it answers with
/// exactly what the application itself believes about the caller. Also the template for a
/// feature tool: inject the service, make one call, unwrap with
/// <see cref="ServiceActionResultExtensions.GetResultOrThrow{T}"/>.
/// </summary>
[McpServerToolType]
[Authorize]
public sealed class WhoAmITool
{
    public sealed record WhoAmIResult(
        string UserId,
        string Name,
        string Email,
        IReadOnlyList<string> Roles,
        IReadOnlyList<string> Permissions);

    [McpServerTool(Name = "whoami", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Returns the signed-in user this AI client acts as: id, name, email, roles and the permission keys that decide which tools and operations are allowed.")]
    public static async Task<WhoAmIResult> WhoAmIAsync(ICurrentUserService currentUser)
    {
        var me = (await currentUser.GetAsync()).GetResultOrThrow();
        var profile = me.Profile;
        return new WhoAmIResult(
            profile?.Id ?? string.Empty,
            profile?.FullName ?? string.Empty,
            profile?.Email ?? string.Empty,
            me.Roles,
            me.Permissions);
    }
}
