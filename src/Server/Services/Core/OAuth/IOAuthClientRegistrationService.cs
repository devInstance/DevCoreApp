using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>Dynamic client registration (RFC 7591), anonymous: <c>POST /oauth/register</c>.</summary>
public interface IOAuthClientRegistrationService
{
    /// <exception cref="OAuthException"><c>invalid_redirect_uri</c> or <c>invalid_client_metadata</c>.</exception>
    Task<OAuthClientRegistrationResponse> RegisterAsync(OAuthClientRegistrationRequest request);
}
