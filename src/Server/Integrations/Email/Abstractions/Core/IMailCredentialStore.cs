// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Holds the OAuth tokens for connected mailboxes, behind an opaque reference.
/// <para>
/// The connected-account entity stores only a <c>CredentialReference</c> string — never a token.
/// Everything that needs to act on a mailbox goes through this store, so where secrets actually
/// live is an implementation detail that can change (encrypted rows now, a secrets manager later)
/// without touching the entity, the port, or any caller.
/// </para>
/// <para>
/// App-level credentials — client id and secret — are not stored here. Those belong to the
/// organization's provider settings (<c>MailProviderSettings</c>, secret encrypted at rest) or to
/// the <c>Mail:Providers</c> configuration fallback. This store exists for the per-user tokens that
/// only come into existence at runtime and are refreshed and revoked on their own schedule — a
/// different lifecycle, and so a different store with a different protector purpose.
/// </para>
/// <para>
/// Implementations must never log, audit or surface token values, and must treat a missing
/// reference as a normal condition rather than an error — a disconnected account's credential is
/// deliberately deleted while the account row survives for its history.
/// </para>
/// </summary>
public interface IMailCredentialStore
{
    /// <summary>
    /// Stores or replaces the tokens for an account and returns the reference to persist on it.
    /// <para>
    /// Pass the existing reference when refreshing so the record is updated in place; pass null
    /// to mint a new one. A refresh that returns no new refresh token must preserve the stored
    /// one rather than overwriting it with null.
    /// </para>
    /// </summary>
    Task<string> SaveAsync(
        string? existingReference,
        MailTokenSet tokens,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a reference to its tokens, or null when the reference is unknown or was revoked.
    /// </summary>
    Task<MailStoredCredential?> GetAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Permanently deletes the stored credential. Called on disconnect, after the provider-side
    /// revocation attempt. Must be idempotent.
    /// </summary>
    Task RemoveAsync(string reference, CancellationToken cancellationToken = default);
}
