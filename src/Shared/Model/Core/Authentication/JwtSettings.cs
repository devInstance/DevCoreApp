namespace DevInstance.DevCoreApp.Shared.Model.Core.Authentication;

public class JwtSettings
{
    public const string SectionName = "JwtSettings";

    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public int AccessTokenExpirationMinutes { get; set; } = 15;
    public int RefreshTokenExpirationDays { get; set; } = 7;

    /// <summary>Refresh-token lifetime of a sign-in without "Stay logged in" (<see cref="JwtLoginRequest.RememberMe"/>).</summary>
    public int SessionRefreshTokenExpirationHours { get; set; } = 24;

    /// <summary>
    /// How long after a refresh token's rotation its reuse is taken for a race between two browser tabs
    /// (refused, but without revoking every session) rather than for theft.
    /// </summary>
    public int RefreshTokenReuseGraceSeconds { get; set; } = 60;
}
