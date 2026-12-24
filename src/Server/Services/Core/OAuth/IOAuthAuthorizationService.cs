using System;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// The authorization endpoint and the consent page behind it. <see cref="BeginAsync"/> is anonymous
/// (<c>GET /oauth/authorize</c>); the consent methods run as the signed-in user (<c>api/oauth/requests</c>).
/// </summary>
public interface IOAuthAuthorizationService
{
    /// <summary>
    /// Validates an authorization request and stores it pending consent. Returns its public id, which
    /// the consent page is opened with.
    /// </summary>
    /// <exception cref="OAuthException">
    /// With <see cref="OAuthException.RedirectUri"/> null when the client or redirect URI cannot be
    /// trusted (show the error); set otherwise (send the browser back with it).
    /// </exception>
    Task<string> BeginAsync(OAuthAuthorizeRequest request);

    Task<ServiceActionResult<OAuthConsentItem>> GetConsentAsync(string requestId);

    /// <summary>Approves the request, binding it to the chosen organization; returns the redirect with the code.</summary>
    Task<ServiceActionResult<OAuthConsentResult>> ApproveAsync(string requestId, OAuthConsentApproval approval);

    /// <summary>Denies the request; returns the redirect with <c>access_denied</c>.</summary>
    Task<ServiceActionResult<OAuthConsentResult>> DenyAsync(string requestId);
}
