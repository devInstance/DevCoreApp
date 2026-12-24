// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// The stored credential is no longer usable and the user must consent again — refresh token
/// revoked, expired, or scopes withdrawn.
/// <para>
/// Distinct from a transient failure because retrying cannot fix it: the caller should move the
/// connection to an error state and prompt the user, not schedule a retry.
/// </para>
/// </summary>
public sealed class MailAuthorizationRequiredException : MailProviderException
{
    public MailAuthorizationRequiredException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
