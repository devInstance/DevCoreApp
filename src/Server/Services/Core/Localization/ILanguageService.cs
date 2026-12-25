using DevInstance.BlazorToolkit.Services;

namespace DevInstance.DevCoreApp.Server.Services.Core.Localization;

/// <summary>
/// The language a user reads. The server itself always runs in English: only emails are written in the
/// language of their recipient, and clients translate everything else.
/// </summary>
public interface ILanguageService
{
    /// <summary>The signed-in user's saved language; null if none is saved or it is no longer supported.</summary>
    Task<ServiceActionResult<string?>> GetUserLanguageAsync();

    /// <summary>Saves the signed-in user's language. 400 for one that is not supported.</summary>
    Task<ServiceActionResult<string>> SetUserLanguageAsync(string language);

    /// <summary>
    /// The language for an email to this account: the saved one, else that of the page the request comes from,
    /// else English.
    /// </summary>
    Task<string> GetRecipientLanguageAsync(Guid applicationUserId);

    /// <summary>Saves another user's language, for an invitation. 400 for one that is not supported.</summary>
    Task SetRecipientLanguageAsync(Guid applicationUserId, string language);

    /// <summary>The supported language with this code. 400 if there is none.</summary>
    string Require(string? language);
}
