using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Client.Services.Core.AccessTokens;

/// <summary>The signed-in user's own personal access tokens (<c>api/me/access-tokens</c>).</summary>
public interface IPersonalAccessTokenService
{
    Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetMyTokensAsync(int top, int page, string[]? sortBy = null, string? search = null);

    /// <summary>The plaintext token is only in this result; it cannot be retrieved again.</summary>
    Task<ServiceActionResult<PersonalAccessTokenCreateResult>> CreateMyTokenAsync(PersonalAccessTokenCreateRequest request);

    Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeMyTokenAsync(string id);
}
