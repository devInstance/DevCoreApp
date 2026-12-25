using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>Turns the server's error codes into text in the user's language.</summary>
public sealed class ErrorTranslator
{
    /// <summary>The server did not answer. Never sent by the server.</summary>
    public const string Unreachable = "Client.Unreachable";

    private readonly IStringLocalizer[] sources;

    public ErrorTranslator(IStringLocalizerFactory factory, IOptions<ErrorTextOptions> options) =>
        sources = options.Value.Resources.Select(factory.Create).ToArray();

    /// <summary>Null in English, and when any of the codes has no text: show the server's message then.</summary>
    public string? Translate(IReadOnlyCollection<ErrorDetail>? details)
    {
        if (ClientLanguage.IsEnglish || details is not { Count: > 0 })
        {
            return null;
        }

        var texts = details.Select(d => Find(d.Code, d.Args)).ToArray();
        return texts.Contains(null) ? null : string.Join(" ", texts);
    }

    public string? Translate(string? code) =>
        string.IsNullOrEmpty(code) ? null : Translate([new ErrorDetail { Code = code }]);

    private string? Find(string code, string[] args) =>
        sources.Select(s => s[code, args.Cast<object>().ToArray()]).FirstOrDefault(t => !t.ResourceNotFound)?.Value;
}
