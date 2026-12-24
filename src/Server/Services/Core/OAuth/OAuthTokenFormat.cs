using System;
using System.Security.Cryptography;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// Shapes of the OAuth secrets: a marker followed by 64 hex characters (32 random bytes), stored as
/// an unsalted SHA-256 — the same reasoning as <see cref="PersonalAccessTokenFormat"/>. The markers
/// let the MCP endpoint tell an OAuth access token from a personal access token without a lookup.
/// </summary>
public static class OAuthTokenFormat
{
    public const string AccessTokenMarker = "oat_";
    public const string RefreshTokenMarker = "ort_";
    public const string CodeMarker = "oac_";
    public const string ClientSecretMarker = "ocs_";

    private const int RandomBytes = 32;

    public static string NewAccessToken() => Generate(AccessTokenMarker);
    public static string NewRefreshToken() => Generate(RefreshTokenMarker);
    public static string NewCode() => Generate(CodeMarker);
    public static string NewClientSecret() => Generate(ClientSecretMarker);

    /// <summary>A public client id: 32 hex characters, no marker (it is not a secret).</summary>
    public static string NewClientId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public static bool LooksLikeAccessToken(string? value) => HasShape(value, AccessTokenMarker);
    public static bool LooksLikeRefreshToken(string? value) => HasShape(value, RefreshTokenMarker);

    public static string Hash(string value) => PersonalAccessTokenFormat.Hash(value);

    /// <summary>Compares a presented secret with a stored hash in constant time.</summary>
    public static bool MatchesHash(string? presented, string storedHash)
    {
        if (string.IsNullOrEmpty(presented))
        {
            return false;
        }
        var a = Convert.FromHexString(Hash(presented));
        var b = Convert.FromHexString(storedHash);
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static string Generate(string marker) => marker + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(RandomBytes));

    private static bool HasShape(string? value, string marker) =>
        value != null
        && value.Length == marker.Length + RandomBytes * 2
        && value.StartsWith(marker, StringComparison.Ordinal);
}
