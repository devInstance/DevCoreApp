#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Configuration;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Localization;

/// <summary>
/// The languages a product offers, from the <c>Languages</c> array in the appsettings of the server and of
/// each client (keep them the same). English is always one of them, and the only one without configuration.
/// </summary>
public sealed class SupportedLanguages
{
    public const string SectionName = "Languages";
    public const string Default = "en-US";

    // Cultures whose own name is not what a user expects to read.
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        [Default] = "English (US)"
    };

    public SupportedLanguages(IEnumerable<string?>? codes = null) =>
        Codes = new[] { Default }
            .Concat((codes ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static SupportedLanguages FromConfiguration(IConfiguration configuration) =>
        new(configuration.GetSection(SectionName).GetChildren().Select(c => c.Value));

    /// <summary>Culture names, the default first.</summary>
    public IReadOnlyList<string> Codes { get; }

    /// <summary>False when there is nothing to choose, so no picker is shown.</summary>
    public bool HasChoice => Codes.Count > 1;

    /// <summary>The supported language with exactly this code, or null.</summary>
    public string? Find(string? code) =>
        Codes.FirstOrDefault(c => c.Equals(code?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The best supported language for a list in order of preference, as a browser sends it: an exact match or
    /// the same language of another region ("uk" and "uk-PL" give "uk-UA"). Null if there is none.
    /// </summary>
    public string? Match(IEnumerable<string?>? preferred) =>
        (preferred ?? []).Select(p => Find(p) ?? Codes.FirstOrDefault(c => IsSameLanguage(c, p))).FirstOrDefault(c => c != null);

    /// <summary>The name of the language in that language: "English (US)", "Українська".</summary>
    public static string NameOf(string code)
    {
        if (Names.TryGetValue(code, out var name))
        {
            return name;
        }

        var culture = CultureInfo.GetCultureInfo(code);
        var native = (culture.IsNeutralCulture ? culture : culture.Parent).NativeName;
        return char.ToUpper(native[0], culture) + native[1..];
    }

    private static bool IsSameLanguage(string code, string? other) =>
        !string.IsNullOrWhiteSpace(other) && Primary(code).Equals(Primary(other), StringComparison.OrdinalIgnoreCase);

    private static string Primary(string code) => code.Trim().Split('-', '_')[0];
}
