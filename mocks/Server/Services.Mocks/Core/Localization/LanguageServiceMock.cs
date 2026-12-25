using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Shared.Model.Core.Localization;
using DevInstance.WebServiceToolkit.Exceptions;

namespace DevInstance.DevCoreApp.Server.Services.Core.Localization;

[BlazorServiceMock]
public class LanguageServiceMock : ILanguageService
{
    // Shared by every request, so that the choice survives the page reload it causes.
    private static string? saved;

    private readonly SupportedLanguages languages;

    public LanguageServiceMock(SupportedLanguages languages) => this.languages = languages;

    public Task<ServiceActionResult<string?>> GetUserLanguageAsync() => Task.FromResult(ServiceActionResult<string?>.OK(languages.Find(saved)));

    public Task<ServiceActionResult<string>> SetUserLanguageAsync(string language)
    {
        saved = Require(language);
        return Task.FromResult(ServiceActionResult<string>.OK(saved));
    }

    public Task<string> GetRecipientLanguageAsync(Guid applicationUserId) => Task.FromResult(SupportedLanguages.Default);

    public Task SetRecipientLanguageAsync(Guid applicationUserId, string language) => Task.CompletedTask;

    public string Require(string? language) => languages.Find(language) ?? throw new BadRequestException($"Unsupported language '{language}'.");
}
