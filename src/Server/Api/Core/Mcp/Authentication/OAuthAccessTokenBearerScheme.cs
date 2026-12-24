using System.Security.Claims;
using System.Text.Encodings.Web;
using DevInstance.DevCoreApp.Server.Api.Core.OAuth;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

public sealed class OAuthAccessTokenBearerScheme : IMcpBearerTokenScheme
{
    public string SchemeName => McpAuthenticationSchemes.OAuthAccessToken;

    public bool CanAuthenticate(string token) => OAuthTokenFormat.LooksLikeAccessToken(token);
}
