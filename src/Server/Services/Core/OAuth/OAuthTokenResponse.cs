using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>RFC 6749 §5.1 token response.</summary>
public class OAuthTokenResponse
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; } = string.Empty;

    [JsonPropertyName("token_type")]
    public string TokenType { get; set; } = "Bearer";

    [JsonPropertyName("expires_in")]
    public int ExpiresIn { get; set; }

    [JsonPropertyName("refresh_token")]
    public string RefreshToken { get; set; } = string.Empty;

    [JsonPropertyName("scope")]
    public string Scope { get; set; } = OAuthScopes.Mcp;
}
