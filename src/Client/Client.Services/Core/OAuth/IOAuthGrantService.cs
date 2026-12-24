using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

namespace DevInstance.DevCoreApp.Client.Services.Core.OAuth;

/// <summary>The signed-in user's connected apps (<c>api/me/oauth-grants</c>).</summary>
public interface IOAuthGrantService
{
    Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetMyGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null);

    Task<ServiceActionResult<OAuthGrantItem>> RevokeMyGrantAsync(string id);
}
