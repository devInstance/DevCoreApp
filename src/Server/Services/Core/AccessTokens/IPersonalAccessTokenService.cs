using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

/// <summary>The signed-in user's own personal access tokens (<c>api/me/access-tokens</c>).</summary>
public interface IPersonalAccessTokenService
{
    Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetMyTokensAsync(
        int top, int page, string[]? sortBy = null, string? search = null);

    /// <summary>
    /// Issues a token for the current user in their current (primary) organization. The plaintext
    /// is only in the result.
    /// </summary>
    Task<ServiceActionResult<PersonalAccessTokenCreateResult>> CreateMyTokenAsync(PersonalAccessTokenCreateRequest request);

    /// <summary>Revokes one of the current user's tokens. Revoking a revoked token is a no-op.</summary>
    Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeMyTokenAsync(string id);
}
