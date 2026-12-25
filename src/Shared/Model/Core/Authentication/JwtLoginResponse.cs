using System;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Authentication;

public class JwtLoginResponse
{
    public bool Succeeded { get; set; }
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? ErrorMessage { get; set; }

    /// <summary>For the client to translate; see <c>ErrorCodes</c>. A rejected sign-in is a 200, so it has no error body.</summary>
    public string? ErrorCode { get; set; }

    public static JwtLoginResponse Success(string accessToken, string refreshToken, DateTime expiresAt) => new()
    {
        Succeeded = true,
        AccessToken = accessToken,
        RefreshToken = refreshToken,
        ExpiresAt = expiresAt
    };

    public static JwtLoginResponse Failure(string errorMessage, string? errorCode = null) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        ErrorCode = errorCode
    };
}
