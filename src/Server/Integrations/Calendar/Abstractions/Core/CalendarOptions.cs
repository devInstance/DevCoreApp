// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// Root of the calendar provider configuration.
/// <para>
/// <b>It binds the same <c>Mail</c> section as the mail port.</b> A calendar connection reuses the
/// mailbox's provider entry — there is one provider list, and duplicating it into a
/// <c>Calendar:Providers</c> section would only invite the two lists to drift out of sync on the
/// key, which must match for an account's <c>ProviderKey</c> to resolve a calendar reader. Only the
/// fields a credential-less reader needs are bound here; client id/secret/scopes are ignored.
/// </para>
/// </summary>
public class CalendarOptions
{
    /// <summary>The mail section — reused deliberately; see the type summary.</summary>
    public const string SectionName = "Mail";

    public string? DefaultProvider { get; set; }

    public List<CalendarProviderOptions> Providers { get; set; } = new();
}
