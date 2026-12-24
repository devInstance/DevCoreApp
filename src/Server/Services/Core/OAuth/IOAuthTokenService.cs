using System;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>The token and revocation endpoints (<c>POST /oauth/token</c>, <c>POST /oauth/revoke</c>), anonymous.</summary>
public interface IOAuthTokenService
{
    /// <summary>Exchanges an authorization code or a refresh token for a new token pair.</summary>
    /// <exception cref="OAuthException">Any protocol error; <c>invalid_client</c> carries status 401.</exception>
    Task<OAuthTokenResponse> ExchangeAsync(OAuthTokenRequest request);

    /// <summary>
    /// RFC 7009. A refresh token revokes its whole grant; an access token only itself. An unknown
    /// token, or one of another client, is ignored — the endpoint answers 200 either way.
    /// </summary>
    /// <exception cref="OAuthException"><c>invalid_client</c> when the client cannot be authenticated.</exception>
    Task RevokeAsync(string? token, string? clientId, string? clientSecret);
}
