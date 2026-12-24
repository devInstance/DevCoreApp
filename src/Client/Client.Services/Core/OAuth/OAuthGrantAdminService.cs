using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

namespace DevInstance.DevCoreApp.Client.Services.Core.OAuth;

[BlazorService]
public class OAuthGrantAdminService : ApiServiceBase, IOAuthGrantAdminService
{
    public OAuthGrantAdminService(IHttpApiContextFactory apiFactory, IScopeManager logManager) : base(apiFactory, logManager) { }

    public Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null) =>
        CallAsync(() => Api<OAuthGrantItem>("api/oauth-grants").Get()
            .Query(new ListQuery { Top = top, Page = page, SortBy = sortBy!, Search = search! })
            .ExecuteAsync<PagedList<OAuthGrantItem>>());

    public Task<ServiceActionResult<OAuthGrantItem>> RevokeGrantAsync(string id) =>
        CallAsync(() => Api<OAuthGrantItem>($"api/oauth-grants/{Segment(id)}/revoke").Post<object?>(null).ExecuteAsync());
}
