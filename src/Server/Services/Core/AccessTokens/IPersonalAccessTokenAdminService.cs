using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

/// <summary>
/// Every user's tokens in the organizations the caller can see (<c>api/access-tokens</c>,
/// <c>Admin.AccessTokens.Manage</c>). Scoping is the organization query filter.
/// </summary>
public interface IPersonalAccessTokenAdminService
{
    Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetTokensAsync(
        int top, int page, string[]? sortBy = null, string? search = null);

    Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeTokenAsync(string id);
}
