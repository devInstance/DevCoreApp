// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Core;

/// <summary>
/// Outcome of a connectivity check against a connected mailbox.
/// <para>
/// Returned rather than thrown, including on failure. This is a diagnostic: callers want the
/// reason to show an admin, not an exception to handle. It is the one operation on the port that
/// is safe to call speculatively.
/// </para>
/// </summary>
public sealed class MailDiagnosticResult
{
    public required bool Success { get; init; }

    /// <summary>The mailbox the credential actually reached. Null when the check failed.</summary>
    public string? MailboxAddress { get; init; }

    /// <summary>Why the check failed, phrased for an operator. Null on success.</summary>
    public string? Error { get; init; }

    /// <summary>
    /// True when the failure means the user must re-consent, as opposed to a transient fault.
    /// Lets a caller distinguish "retry later" from "prompt the user" without parsing
    /// <see cref="Error"/>.
    /// </summary>
    public bool RequiresReauthorization { get; init; }

    public TimeSpan Duration { get; init; }

    public static MailDiagnosticResult Ok(string? mailboxAddress, TimeSpan duration)
        => new() { Success = true, MailboxAddress = mailboxAddress, Duration = duration };

    public static MailDiagnosticResult Failed(string error, TimeSpan duration, bool requiresReauthorization = false)
        => new()
        {
            Success = false,
            Error = error,
            Duration = duration,
            RequiresReauthorization = requiresReauthorization
        };
}
