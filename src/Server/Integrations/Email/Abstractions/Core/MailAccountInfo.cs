// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Identifies the mailbox a credential actually belongs to. Read once at connect time so the
/// stored connection records the real mailbox address rather than whatever the user typed.
/// </summary>
public sealed class MailAccountInfo
{
    /// <summary>The mailbox's primary SMTP address.</summary>
    public required string EmailAddress { get; init; }

    public string? DisplayName { get; init; }

    /// <summary>The provider's stable account identifier, opaque and provider-scoped.</summary>
    public string? ExternalAccountId { get; init; }
}
