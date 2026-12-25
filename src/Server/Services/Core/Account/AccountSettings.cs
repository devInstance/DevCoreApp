namespace DevInstance.DevCoreApp.Server.Services.Core.Account;

/// <summary>Keys of the account settings in the <c>Settings</c> table (docs/Settings.md).</summary>
public static class AccountSettings
{
    public const string Category = "Account";

    /// <summary>
    /// Whether anyone may create an account on the register page. Off by default. Read at system level
    /// only, so neither an organization nor a user can open it.
    /// </summary>
    public const string OpenRegistration = "OpenRegistration";
}
