using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using DevInstance.DevCoreApp.Client.Services.Core.Localization;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Xunit;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core.Localization;

public class ResourceTests
{
    private static Dictionary<string, string> Load(Type type, string culture)
    {
        // tryParents: false, or a missing translation would silently be the English text.
        var set = new ResourceManager(type).GetResourceSet(culture == "" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture),
            createIfNotExists: true, tryParents: false);
        Assert.NotNull(set);
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    private static string[] Placeholders(string text) => Regex.Matches(text, @"\{\d+[^}]*\}").Select(m => m.Value).Distinct().Order().ToArray();

    [Theory]
    [InlineData(typeof(Texts))]
    [InlineData(typeof(ErrorMessages))]
    [InlineData(typeof(ValidationMessages))]
    public void Every_text_exists_in_both_languages_with_the_same_placeholders(Type type)
    {
        var english = Load(type, "");
        var ukrainian = Load(type, "uk-UA");

        Assert.NotEmpty(english);
        Assert.Equal(english.Keys.Order(), ukrainian.Keys.Order());
        Assert.All(english, e => Assert.Equal(Placeholders(e.Value), Placeholders(ukrainian[e.Key])));
    }

    [Theory]
    [InlineData(typeof(Texts))]
    [InlineData(typeof(ErrorMessages))]
    [InlineData(typeof(ValidationMessages))]
    public void Texts_follow_the_typography_rules(Type type)
    {
        Assert.All(Load(type, "uk-UA").Values, t => Assert.DoesNotContain("'", t));
        Assert.All(Load(type, "").Values.Concat(Load(type, "uk-UA").Values), t => Assert.DoesNotContain("\u2014", t));
    }

    [Fact]
    public void Every_error_code_has_a_text()
    {
        var codes = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.Name != nameof(ErrorCodes.IdentityPrefix)).Select(f => (string)f.GetRawConstantValue()!);

        Assert.Subset(Load(typeof(ErrorMessages), "").Keys.ToHashSet(), codes.ToHashSet());
    }
}
