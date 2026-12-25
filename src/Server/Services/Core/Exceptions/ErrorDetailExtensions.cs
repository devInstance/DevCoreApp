using DevInstance.DevCoreApp.Shared.Model.Core.Common;

namespace DevInstance.DevCoreApp.Server.Services.Core.Exceptions;

/// <summary>
/// Attaches the <see cref="ErrorCodes"/> of an error to its exception, whatever the exception's type:
/// <c>throw new BadRequestException("Invalid link.").WithCode(ErrorCodes.InvalidResetLink)</c>.
/// The API sends them next to the English message.
/// </summary>
public static class ErrorDetailExtensions
{
    private const string Key = "DevCoreApp.ErrorDetails";

    public static TException WithCode<TException>(this TException exception, string code, params string[] args) where TException : Exception =>
        exception.WithDetails(new ErrorDetail { Code = code, Args = args });

    public static TException WithDetails<TException>(this TException exception, params ErrorDetail[] details) where TException : Exception
    {
        exception.Data[Key] = details;
        return exception;
    }

    public static ErrorDetail[]? GetErrorDetails(this Exception exception) => exception.Data[Key] as ErrorDetail[];
}
