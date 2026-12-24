using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

namespace DevInstance.DevCoreApp.Client.Services.Core.OAuth;

[BlazorService]
public class OAuthGrantService : ApiServiceBase, IOAuthGrantService
{
    public OAuthGrantService(IHttpApiContextFactory apiFactory, IScopeManager logManager) : base(apiFactory, logManager) { }

    public Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetMyGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null) =>
        CallAsync(() => Api<OAuthGrantItem>("api/me/oauth-grants").Get()
            .Query(new ListQuery { Top = top, Page = page, SortBy = sortBy!, Search = search! })
            .ExecuteAsync<PagedList<OAuthGrantItem>>());

    public Task<ServiceActionResult<OAuthGrantItem>> RevokeMyGrantAsync(string id) =>
        CallAsync(() => Api<OAuthGrantItem>($"api/me/oauth-grants/{Segment(id)}/revoke").Post<object?>(null).ExecuteAsync());
}
