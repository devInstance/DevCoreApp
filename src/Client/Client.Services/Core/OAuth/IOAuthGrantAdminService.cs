using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

namespace DevInstance.DevCoreApp.Client.Services.Core.OAuth;

/// <summary>Every user's connected apps in the administrator's organizations (<c>api/oauth-grants</c>).</summary>
public interface IOAuthGrantAdminService
{
    Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null);

    Task<ServiceActionResult<OAuthGrantItem>> RevokeGrantAsync(string id);
}
