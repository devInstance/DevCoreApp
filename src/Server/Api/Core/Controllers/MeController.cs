using DevInstance.DevCoreApp.Server.Services.Core.Appearance;
using DevInstance.DevCoreApp.Server.Services.Core.Localization;
using DevInstance.DevCoreApp.Server.Services.Core.UserAdmin;
using DevInstance.DevCoreApp.Shared.Model.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>
/// The signed-in user: identity/permissions for the client shell, own profile, and preferences.
/// </summary>
[Route("api/me")]
[Authorize]
public class MeController : ApiControllerBase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IUserProfileService _profiles;
    private readonly IThemeService _theme;
    private readonly ILanguageService _language;

    public MeController(ICurrentUserService currentUser, IUserProfileService profiles, IThemeService theme, ILanguageService language)
    {
        _currentUser = currentUser;
        _profiles = profiles;
        _theme = theme;
        _language = language;
    }

    [HttpGet]
    public Task<ActionResult<CurrentUserItem>> GetAsync()
        => HandleServiceAsync(() => _currentUser.GetAsync());

    [HttpGet("profile")]
    public ActionResult<UserProfileItem> GetProfile()
        => HandleService(() => _profiles.GetCurrentUser());

    [HttpPut("profile")]
    public Task<ActionResult<UserProfileItem>> UpdateProfileAsync([FromBody] UserProfileItem profile)
        => HandleServiceAsync(() => _profiles.UpdateCurrentUserAsync(profile));

    [HttpGet("theme")]
    public Task<ActionResult<string>> GetThemeAsync()
        => HandleServiceAsync(() => _theme.GetUserThemeAsync());

    /// <summary>Body is a JSON string: "Light", "Dark" or "System".</summary>
    [HttpPut("theme")]
    public Task<ActionResult<string>> SetThemeAsync([FromBody] string theme)
        => HandleServiceAsync(() => _theme.SetUserThemeAsync(theme));

    /// <summary>The saved language, or null.</summary>
    [HttpGet("language")]
    public Task<ActionResult<string?>> GetLanguageAsync()
        => HandleServiceAsync(() => _language.GetUserLanguageAsync());

    /// <summary>Body is a JSON string: one of the configured <c>Languages</c>, such as "uk-UA".</summary>
    [HttpPut("language")]
    public Task<ActionResult<string>> SetLanguageAsync([FromBody] string language)
        => HandleServiceAsync(() => _language.SetUserLanguageAsync(language));
}
