namespace DevInstance.DevCoreApp.Client.Services.Core.Api;

/// <summary>
/// Names and options of the HTTP clients the WASM apps use to reach the server.
/// </summary>
public static class ApiClient
{
    /// <summary>Client for every <c>/api</c> call: base address = API origin, bearer token attached by <see cref="Auth.AuthTokenHandler"/>.</summary>
    public const string HttpClientName = "DevCoreApp.Api";

    /// <summary>
    /// Client for <c>api/auth</c> login and refresh. It has no <see cref="Auth.AuthTokenHandler"/>,
    /// so a token refresh can never trigger another refresh.
    /// </summary>
    public const string AuthHttpClientName = "DevCoreApp.Auth";
}
