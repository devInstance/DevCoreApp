using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>PKCE (RFC 7636), S256 only.</summary>
public static class Pkce
{
    public const string MethodS256 = "S256";

    /// <summary>An S256 challenge is the unpadded base64url of a SHA-256: exactly 43 characters.</summary>
    public static bool IsValidChallenge(string? challenge) =>
        challenge is { Length: 43 } && challenge.All(IsBase64UrlChar);

    /// <summary>43 to 128 characters of <c>[A-Za-z0-9-._~]</c>.</summary>
    public static bool IsValidVerifier(string? verifier) =>
        verifier is { Length: >= 43 and <= 128 } && verifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~');

    public static string ComputeChallenge(string verifier) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool Verify(string? verifier, string challenge) =>
        IsValidVerifier(verifier)
        && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(ComputeChallenge(verifier!)),
            Encoding.ASCII.GetBytes(challenge));

    private static bool IsBase64UrlChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
}
