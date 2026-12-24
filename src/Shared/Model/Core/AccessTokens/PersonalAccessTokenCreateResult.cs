using System;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;

public class PersonalAccessTokenCreateResult
{
    public PersonalAccessTokenItem Token { get; set; } = default!;

    /// <summary>The token itself. Only in this response — it is not stored and cannot be shown again.</summary>
    public string PlainTextToken { get; set; } = string.Empty;
}
