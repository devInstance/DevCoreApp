// Copyright (c) DevInstance LLC. All rights reserved.

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace DevInstance.DevCoreApp.Server.Services.Core.Account;

/// <summary>
/// The account-page routes that appear inside emailed links.
/// <para>
/// These are string-matched against the <c>@page</c> directives in <c>UI/Pages/Account/</c>. They
/// live here as constants because a link built by hand is a link that silently 404s: the password
/// reset mail spelled its route <c>Account/ResetPassword</c> against a page routed
/// <c>/account/reset-password</c>, which routing does not reconcile — case is ignored, the missing
/// hyphen is not.
/// </para>
/// </summary>
public static class AccountRoutes
{
    public const string ConfirmEmail = "/account/confirm-email";
    public const string ResetPassword = "/account/reset-password";
    public const string Login = "/account/login";
}
