using System;
using System.Security.Cryptography;
using System.Text;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

/// <summary>
/// The shape of a personal access token: <c>pat_</c> followed by 64 hex characters (32 random
/// bytes). The marker lets an authentication handler tell a PAT from any other bearer token without
/// a database lookup; the entropy makes an unsalted SHA-256 the right hash — it cannot be guessed,
/// and a fast hash keeps the per-request lookup cheap.
/// </summary>
public static class PersonalAccessTokenFormat
{
    public const string Marker = "pat_";

    /// <summary>Characters kept in clear (<c>pat_</c> + 8) so a user can tell tokens apart.</summary>
    public const int DisplayPrefixLength = 12;

    private const int RandomBytes = 32;

    public static string Generate() => Marker + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(RandomBytes));

    public static bool LooksLikeToken(string? value) =>
        value != null
        && value.Length == Marker.Length + RandomBytes * 2
        && value.StartsWith(Marker, StringComparison.Ordinal);

    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static string DisplayPrefix(string token) => token[..DisplayPrefixLength];
}
