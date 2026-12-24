using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Client.Services.Core.AccessTokens;

[BlazorService]
public class PersonalAccessTokenAdminService : ApiServiceBase, IPersonalAccessTokenAdminService
{
    public PersonalAccessTokenAdminService(IHttpApiContextFactory apiFactory, IScopeManager logManager) : base(apiFactory, logManager) { }

    public Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetTokensAsync(int top, int page, string[]? sortBy = null, string? search = null) =>
        CallAsync(() => Api<PersonalAccessTokenItem>("api/access-tokens").Get()
            .Query(new ListQuery { Top = top, Page = page, SortBy = sortBy!, Search = search! })
            .ExecuteAsync<PagedList<PersonalAccessTokenItem>>());

    public Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeTokenAsync(string id) =>
        CallAsync(() => Api<PersonalAccessTokenItem>($"api/access-tokens/{Segment(id)}/revoke").Post<object?>(null).ExecuteAsync());
}
