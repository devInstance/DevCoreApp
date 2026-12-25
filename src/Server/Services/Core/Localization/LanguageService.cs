using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Server.Services.Core.Settings;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Localization;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Http;

namespace DevInstance.DevCoreApp.Server.Services.Core.Localization;

[BlazorService]
public class LanguageService : ILanguageService
{
    private const string Category = "Appearance";
    private const string Key = "Language";

    private readonly SupportedLanguages languages;
    private readonly ISettingsService settings;
    private readonly IAuthorizationContext authorizationContext;
    private readonly IHttpContextAccessor httpContextAccessor;
    private readonly IScopeLog log;

    public LanguageService(IScopeManager logManager, SupportedLanguages languages, ISettingsService settings,
                           IAuthorizationContext authorizationContext, IHttpContextAccessor httpContextAccessor)
    {
        log = logManager.CreateLogger(this);
        this.languages = languages;
        this.settings = settings;
        this.authorizationContext = authorizationContext;
        this.httpContextAccessor = httpContextAccessor;
    }

    public async Task<ServiceActionResult<string?>> GetUserLanguageAsync()
    {
        using var l = log.TraceScope();
        return ServiceActionResult<string?>.OK(await FindSavedAsync(CurrentUserId));
    }

    public async Task<ServiceActionResult<string>> SetUserLanguageAsync(string language)
    {
        using var l = log.TraceScope();
        var supported = Require(language);
        await SaveAsync(CurrentUserId, supported);
        l.I($"User language set to: {supported}");
        return ServiceActionResult<string>.OK(supported);
    }

    public async Task<string> GetRecipientLanguageAsync(Guid applicationUserId) =>
        await FindSavedAsync(applicationUserId) ?? languages.Match(RequestLanguages()) ?? SupportedLanguages.Default;

    public Task SetRecipientLanguageAsync(Guid applicationUserId, string language) => SaveAsync(applicationUserId, Require(language));

    public string Require(string? language) => languages.Find(language)
        ?? throw new BadRequestException($"Unsupported language '{language}'. Valid values: {string.Join(", ", languages.Codes)}.")
            .WithCode(ErrorCodes.UnsupportedLanguage);

    private Guid CurrentUserId => authorizationContext.CurrentProfile?.ApplicationUserId
        ?? throw new UnauthorizedException("No user profile for the current user.");

    private async Task<string?> FindSavedAsync(Guid userId) =>
        languages.HasChoice ? languages.Find(await settings.GetForUserAsync<string>(Category, Key, userId)) : null;

    // At user scope alone, so that there is one row even if the user's primary organization changes.
    private Task SaveAsync(Guid userId, string language) => settings.SetAsync(Category, Key, language, null, null, userId);

    // The clients send the language of their page as Accept-Language. There is no request in a background job.
    private IEnumerable<string> RequestLanguages() =>
        httpContextAccessor.HttpContext?.Request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(h => h.Quality ?? 1).Select(h => h.Value.ToString()) ?? [];
}
