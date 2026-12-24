using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

namespace DevInstance.DevCoreApp.Client.Services.Core.OAuth;

/// <summary>
/// The consent page's calls (<c>api/oauth/requests</c>): the consent half of the server's
/// <c>IOAuthAuthorizationService</c> — its anonymous half is the protocol endpoint, which no page calls.
/// </summary>
public interface IOAuthConsentService
{
    Task<ServiceActionResult<OAuthConsentItem>> GetConsentAsync(string requestId);

    /// <summary>The result's <see cref="OAuthConsentResult.RedirectUrl"/> carries the code back to the client.</summary>
    Task<ServiceActionResult<OAuthConsentResult>> ApproveAsync(string requestId, OAuthConsentApproval approval);

    Task<ServiceActionResult<OAuthConsentResult>> DenyAsync(string requestId);
}
