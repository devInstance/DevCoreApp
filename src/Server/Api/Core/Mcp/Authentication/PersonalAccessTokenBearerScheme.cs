using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp.Authentication;

public sealed class PersonalAccessTokenBearerScheme : IMcpBearerTokenScheme
{
    public string SchemeName => McpAuthenticationSchemes.PersonalAccessToken;

    public bool CanAuthenticate(string token) => token.StartsWith(PersonalAccessTokenFormat.Marker, StringComparison.Ordinal);
}
