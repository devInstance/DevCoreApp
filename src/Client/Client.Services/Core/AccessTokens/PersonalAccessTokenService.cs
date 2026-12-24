using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Client.Services.Core.AccessTokens;

[BlazorService]
public class PersonalAccessTokenService : ApiServiceBase, IPersonalAccessTokenService
{
    public PersonalAccessTokenService(IHttpApiContextFactory apiFactory, IScopeManager logManager) : base(apiFactory, logManager) { }

    public Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetMyTokensAsync(int top, int page, string[]? sortBy = null, string? search = null) =>
        CallAsync(() => Api<PersonalAccessTokenItem>("api/me/access-tokens").Get()
            .Query(new ListQuery { Top = top, Page = page, SortBy = sortBy!, Search = search! })
            .ExecuteAsync<PagedList<PersonalAccessTokenItem>>());

    public Task<ServiceActionResult<PersonalAccessTokenCreateResult>> CreateMyTokenAsync(PersonalAccessTokenCreateRequest request) =>
        CallAsync(() => Api<PersonalAccessTokenCreateResult>("api/me/access-tokens").Post<PersonalAccessTokenCreateRequest>(request).ExecuteAsync());

    public Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeMyTokenAsync(string id) =>
        CallAsync(() => Api<PersonalAccessTokenItem>($"api/me/access-tokens/{Segment(id)}/revoke").Post<object?>(null).ExecuteAsync());
}
