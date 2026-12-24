// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// A single mail participant, normalized across providers.
/// </summary>
/// <param name="Address">The SMTP address, lower-cased by <see cref="Normalized"/> for comparison.</param>
/// <param name="DisplayName">Friendly name, when the provider supplies one.</param>
public sealed record MailAddress(string Address, string? DisplayName = null)
{
    /// <summary>
    /// Lower-cased, trimmed address for equality checks. Address comparison must always go
    /// through this — SMTP addresses are case-insensitive in the domain part and virtually
    /// all real-world mail treats the local part as case-insensitive too, so comparing raw
    /// provider strings produces false mismatches when matching against stored addresses.
    /// </summary>
    public string Normalized => Address.Trim().ToLowerInvariant();
}
