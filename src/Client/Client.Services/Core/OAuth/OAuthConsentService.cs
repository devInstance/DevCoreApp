using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

namespace DevInstance.DevCoreApp.Client.Services.Core.OAuth;

[BlazorService]
public class OAuthConsentService : ApiServiceBase, IOAuthConsentService
{
    public OAuthConsentService(IHttpApiContextFactory apiFactory, IScopeManager logManager) : base(apiFactory, logManager) { }

    public Task<ServiceActionResult<OAuthConsentItem>> GetConsentAsync(string requestId) =>
        CallAsync(() => Api<OAuthConsentItem>($"api/oauth/requests/{Segment(requestId)}").Get().ExecuteAsync());

    public Task<ServiceActionResult<OAuthConsentResult>> ApproveAsync(string requestId, OAuthConsentApproval approval) =>
        CallAsync(() => Api<OAuthConsentResult>($"api/oauth/requests/{Segment(requestId)}/approve").Post<OAuthConsentApproval>(approval).ExecuteAsync());

    public Task<ServiceActionResult<OAuthConsentResult>> DenyAsync(string requestId) =>
        CallAsync(() => Api<OAuthConsentResult>($"api/oauth/requests/{Segment(requestId)}/deny").Post<object?>(null).ExecuteAsync());
}
