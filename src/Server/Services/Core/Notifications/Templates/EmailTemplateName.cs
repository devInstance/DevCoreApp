namespace DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;

public static class EmailTemplateName
{
    public const string Registration = "Registration";
    public const string ConfirmEmail = "ConfirmEmail";
    public const string PasswordResetLink = "PasswordResetLink";
    public const string PasswordResetCode = "PasswordResetCode";

    /// <summary>
    /// The email carries a link or code that lets its reader into the account. The email log shows its text
    /// to system administrators only.
    /// </summary>
    public static bool GivesAccountAccess(string? templateName) =>
        templateName is Registration or ConfirmEmail or PasswordResetLink or PasswordResetCode;
}
