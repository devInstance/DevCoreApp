using System;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// A protocol error of the OAuth endpoints. These do not use the <c>/api</c> error shape: the
/// endpoint writes <c>{ "error", "error_description" }</c> with <see cref="StatusCode"/>, or — for an
/// authorization request whose client and redirect URI are already trusted — sends the browser back
/// to <see cref="RedirectUri"/> with the error.
/// </summary>
public sealed class OAuthException : Exception
{
    public OAuthException(string error, string description, int statusCode = 400)
        : base(description)
    {
        Error = error;
        Description = description;
        StatusCode = statusCode;
    }

    public string Error { get; }

    public string Description { get; }

    public int StatusCode { get; }

    /// <summary>
    /// Set only for authorization-endpoint errors after the client and redirect URI were validated.
    /// Null means the error must be shown to the user, never redirected (RFC 6749 §4.1.2.1).
    /// </summary>
    public string? RedirectUri { get; init; }

    public string? State { get; init; }

    public static OAuthException InvalidClient(string description) => new(OAuthErrors.InvalidClient, description, 401);

    public static OAuthException InvalidGrant(string description) => new(OAuthErrors.InvalidGrant, description);

    public static OAuthException InvalidRequest(string description) => new(OAuthErrors.InvalidRequest, description);
}
