// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Inputs for building the provider's OAuth consent URL.
/// </summary>
public sealed class MailAuthorizationRequest
{
    /// <summary>Where the provider sends the user back. Must match what the app registration allows.</summary>
    public required string RedirectUri { get; init; }

    /// <summary>
    /// Opaque anti-forgery value echoed back on the callback. The caller generates it, stores it
    /// against the pending connection, and must reject a callback whose state does not match.
    /// </summary>
    public required string State { get; init; }

    /// <summary>
    /// Pre-fills the account picker with the signing-in user's address. A hint only — the user
    /// can still consent with a different mailbox, so the connection records whatever
    /// <see cref="IMailProvider.GetAccountAsync"/> reports rather than this value.
    /// </summary>
    public string? LoginHint { get; init; }

    /// <summary>
    /// PKCE challenge — the S256 hash of the verifier the caller will present at redemption.
    /// <para>
    /// Sent even though this is a confidential client holding a secret. Some providers require it
    /// regardless of client type (Entra does for anything it classes as a public or cross-origin
    /// client, including <c>.localhost</c> development hosts, and rejects the authorization request
    /// outright with <c>AADSTS9002325</c>); the rest ignore it. OAuth 2.1 recommends it universally,
    /// so sending it always is both simpler and stricter than deciding per provider.
    /// </para>
    /// <para>Null leaves PKCE out of the request entirely.</para>
    /// </summary>
    public string? CodeChallenge { get; init; }
}
