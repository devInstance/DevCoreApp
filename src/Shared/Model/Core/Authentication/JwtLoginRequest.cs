using System.ComponentModel.DataAnnotations;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Authentication;

public class JwtLoginRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// True: the session lasts <see cref="JwtSettings.RefreshTokenExpirationDays"/> without use and the
    /// client keeps it across browser restarts. False: <see cref="JwtSettings.SessionRefreshTokenExpirationHours"/>,
    /// kept only for the browser session.
    /// </summary>
    public bool RememberMe { get; set; }
}
