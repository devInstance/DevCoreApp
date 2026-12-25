using System.Globalization;

namespace DevInstance.DevCoreApp.Shared.Utils.Core.Localization;

/// <summary>
/// Picks the plural form for a number, after the Unicode CLDR rules. Add a language here when a product
/// supports one whose rule differs from English.
/// </summary>
public static class PluralRules
{
    public static PluralForm Select(decimal number, CultureInfo culture)
    {
        number = Math.Abs(number);
        return culture.TwoLetterISOLanguageName switch
        {
            "uk" => Ukrainian(number),
            _ => number == 1 ? PluralForm.One : PluralForm.Other
        };
    }

    // 1, 21, 31: one. 2-4, 22-24: few. 0, 5-20, 25-30, 11-14, 111: many. 1.5: other.
    private static PluralForm Ukrainian(decimal number)
    {
        if (number != decimal.Truncate(number))
        {
            return PluralForm.Other;
        }

        var lastTwo = number % 100;
        return (number % 10, lastTwo is >= 11 and <= 14) switch
        {
            (1, false) => PluralForm.One,
            (2 or 3 or 4, false) => PluralForm.Few,
            _ => PluralForm.Many
        };
    }
}
