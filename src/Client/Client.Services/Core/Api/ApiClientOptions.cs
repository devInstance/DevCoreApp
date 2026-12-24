namespace DevInstance.DevCoreApp.Client.Services.Core.Api;

/// <summary>Where the API lives. Same origin as the app unless configured (<c>ApiBaseUrl</c>).</summary>
public sealed class ApiClientOptions
{
    public ApiClientOptions(Uri baseAddress)
    {
        // A trailing slash makes relative paths ("api/me") resolve under the base, not beside it.
        BaseAddress = baseAddress.AbsoluteUri.EndsWith('/') ? baseAddress : new Uri(baseAddress.AbsoluteUri + "/");
    }

    public Uri BaseAddress { get; }
}
