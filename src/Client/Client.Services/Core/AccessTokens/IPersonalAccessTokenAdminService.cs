using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Client.Services.Core.AccessTokens;

/// <summary>Every user's tokens in the administrator's organizations (<c>api/access-tokens</c>).</summary>
public interface IPersonalAccessTokenAdminService
{
    Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetTokensAsync(int top, int page, string[]? sortBy = null, string? search = null);

    Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeTokenAsync(string id);
}
