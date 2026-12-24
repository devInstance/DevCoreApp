// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Tokens resolved from <see cref="IMailCredentialStore"/>.
/// </summary>
public sealed class MailStoredCredential
{
    public required string AccessToken { get; init; }

    public string? RefreshToken { get; init; }

    /// <summary>Absolute expiry of <see cref="AccessToken"/>, UTC.</summary>
    public DateTime ExpiresAtUtc { get; init; }

    public string? Scopes { get; init; }

    /// <summary>
    /// True when the access token is at or near expiry and should be refreshed before use.
    /// The margin absorbs clock skew and the round trip, so a token does not expire mid-request.
    /// </summary>
    public bool IsExpiring(DateTime utcNow, TimeSpan? margin = null)
        => ExpiresAtUtc <= utcNow.Add(margin ?? TimeSpan.FromMinutes(5));
}
