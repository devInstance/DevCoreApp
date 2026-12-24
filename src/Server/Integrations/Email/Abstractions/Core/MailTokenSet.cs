// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// The result of an OAuth code exchange or refresh.
/// </summary>
/// <remarks>
/// The caller is responsible for encrypting <see cref="RefreshToken"/> before it reaches the
/// database. Nothing in this project persists anything.
/// </remarks>
public sealed class MailTokenSet
{
    public required string AccessToken { get; init; }

    /// <summary>
    /// Null when the provider did not return a new refresh token on refresh — in that case the
    /// previously stored one remains valid and must be kept, not overwritten with null.
    /// </summary>
    public string? RefreshToken { get; init; }

    /// <summary>Absolute expiry of <see cref="AccessToken"/>, UTC.</summary>
    public DateTime ExpiresAtUtc { get; init; }

    /// <summary>Space-separated scopes actually granted, which may be narrower than requested.</summary>
    public string? Scopes { get; init; }
}
