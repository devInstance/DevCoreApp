using System.Globalization;
using DevInstance.DevCoreApp.Shared.Utils.Core.Localization;
using Microsoft.Extensions.Localization;

namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

public static class PluralLocalizerExtensions
{
    /// <summary>
    /// A text that depends on a number. <c>Plural("Tasks", 5)</c> looks up <c>Tasks_many</c> in Ukrainian and
    /// <c>Tasks_other</c> in English, with the number as <c>{0}</c> and <paramref name="args"/> from <c>{1}</c>.
    /// Ukrainian needs <c>_one</c>, <c>_few</c>, <c>_many</c> and, for fractions, <c>_other</c>; English <c>_one</c> and <c>_other</c>.
    /// </summary>
    public static string Plural(this IStringLocalizer localizer, string key, decimal number, params object[] args)
    {
        var form = PluralRules.Select(number, CultureInfo.CurrentUICulture);
        object[] values = [number, .. args];
        var text = localizer[$"{key}_{form.ToString().ToLowerInvariant()}", values];
        return text.ResourceNotFound ? localizer[$"{key}_other", values] : text;
    }
}
