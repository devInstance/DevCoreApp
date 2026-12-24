// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace DevInstance.DevCoreApp.Server.Services.Core.Account;

/// <summary>
/// Builds absolute links to the account pages for delivery by email — or for an administrator to
/// copy and hand over out of band.
/// <para>
/// <b>This exists so there is exactly one of them.</b> The same invitation URL is built from three
/// places that do not share a request: the New User page, the Edit User page's resend button, and
/// the bulk import handler, which runs on the background queue with no <see cref="HttpContext"/> at
/// all. That last caller is why <see cref="TryBuildBase"/> can return null rather than throw.
/// </para>
/// </summary>
public interface IAccountLinkBuilder
{
    /// <summary>The public origin, or null when it can be resolved from neither config nor request.</summary>
    string? TryBuildBase();

    /// <summary>
    /// The invitation link: confirms the email address and, for a user who has no password yet,
    /// offers the set-password form. Null when the origin cannot be resolved.
    /// </summary>
    string? BuildInvitationLink(Guid applicationUserId, string encodedCode);
}
