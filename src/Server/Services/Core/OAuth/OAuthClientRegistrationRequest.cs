using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>RFC 7591 registration request. Fields this server does not use are ignored.</summary>
public class OAuthClientRegistrationRequest
{
    [JsonPropertyName("redirect_uris")]
    public List<string>? RedirectUris { get; set; }

    [JsonPropertyName("client_name")]
    public string? ClientName { get; set; }

    [JsonPropertyName("client_uri")]
    public string? ClientUri { get; set; }

    [JsonPropertyName("token_endpoint_auth_method")]
    public string? TokenEndpointAuthMethod { get; set; }

    [JsonPropertyName("grant_types")]
    public List<string>? GrantTypes { get; set; }

    [JsonPropertyName("response_types")]
    public List<string>? ResponseTypes { get; set; }

    [JsonPropertyName("scope")]
    public string? Scope { get; set; }
}
