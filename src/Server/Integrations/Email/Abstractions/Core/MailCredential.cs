// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// A ready-to-use credential for a single mailbox. Callers obtain this from the connection
/// service, which decrypts and refreshes as needed — adapters never see a refresh token
/// except in the explicit refresh/revoke calls, and never see stored ciphertext at all.
/// </summary>
public sealed class MailCredential
{
    public required string AccessToken { get; init; }

    /// <summary>
    /// The mailbox this credential addresses. Adapters that support acting on behalf of a
    /// mailbox other than the token's own subject use this; single-mailbox delegated
    /// providers can ignore it.
    /// </summary>
    public string? MailboxAddress { get; init; }
}
