using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>The form of <c>/oauth/token</c>, with the client credentials from the form or the Basic header.</summary>
public class OAuthTokenRequest
{
    public string? GrantType { get; set; }
    public string? Code { get; set; }
    public string? RedirectUri { get; set; }
    public string? CodeVerifier { get; set; }
    public string? RefreshToken { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? Resource { get; set; }
    public string? Scope { get; set; }
}
