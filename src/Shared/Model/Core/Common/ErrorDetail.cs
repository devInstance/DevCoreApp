using System;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Common;

/// <summary>One error in a form that a client can translate: a code (see <see cref="ErrorCodes"/>) and the values for its text.</summary>
public class ErrorDetail
{
    public string Code { get; set; } = "";

    public string[] Args { get; set; } = Array.Empty<string>();
}
