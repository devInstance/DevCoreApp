namespace DevInstance.DevCoreApp.Shared.Model.Core.Common;

/// <summary>
/// Stable names of the errors that users see outside the administration pages. The server sends one with its
/// English message and the client translates it (<c>ErrorMessages.resx</c>). Never rename a code.
/// </summary>
public static class ErrorCodes
{
    public const string Unexpected = "Unexpected";

    public const string InvalidCredentials = "Auth.InvalidCredentials";
    public const string AccountNotActive = "Auth.AccountNotActive";

    public const string RegistrationClosed = "Account.RegistrationClosed";
    public const string InvalidResetLink = "Account.InvalidResetLink";
    public const string InvalidConfirmationLink = "Account.InvalidConfirmationLink";
    public const string InvalidInvitationLink = "Account.InvalidInvitationLink";

    /// <summary>Prefix for the codes of ASP.NET Identity, such as <c>Identity.PasswordTooShort</c>.</summary>
    public const string IdentityPrefix = "Identity.";

    public const string UnsupportedLanguage = "Me.UnsupportedLanguage";

    public const string ConsentNoOrganization = "Consent.NoOrganization";
    public const string ConsentChooseOrganization = "Consent.ChooseOrganization";
    public const string ConsentNotFound = "Consent.NotFound";
    public const string ConsentAnswered = "Consent.Answered";
    public const string ConsentExpired = "Consent.Expired";
}
