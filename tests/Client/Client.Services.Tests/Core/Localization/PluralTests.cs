using System.Globalization;
using DevInstance.DevCoreApp.Client.Services.Core.Localization;
using DevInstance.DevCoreApp.Shared.Utils.Core.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core.Localization;

[Collection(LanguageCollection.Name)]
public class PluralTests
{
    [Theory]
    [InlineData("0", PluralForm.Many, PluralForm.Other)]
    [InlineData("1", PluralForm.One, PluralForm.One)]
    [InlineData("2", PluralForm.Few, PluralForm.Other)]
    [InlineData("5", PluralForm.Many, PluralForm.Other)]
    [InlineData("11", PluralForm.Many, PluralForm.Other)]
    [InlineData("12", PluralForm.Many, PluralForm.Other)]
    [InlineData("21", PluralForm.One, PluralForm.Other)]
    [InlineData("22", PluralForm.Few, PluralForm.Other)]
    [InlineData("25", PluralForm.Many, PluralForm.Other)]
    [InlineData("111", PluralForm.Many, PluralForm.Other)]
    [InlineData("1.5", PluralForm.Other, PluralForm.Other)]
    [InlineData("-1", PluralForm.One, PluralForm.One)]
    public void The_form_follows_the_number(string number, PluralForm ukrainian, PluralForm english)
    {
        var value = decimal.Parse(number, CultureInfo.InvariantCulture);
        Assert.Equal(ukrainian, PluralRules.Select(value, CultureInfo.GetCultureInfo("uk-UA")));
        Assert.Equal(english, PluralRules.Select(value, CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public void A_text_is_found_by_the_form_and_falls_back_to_other()
    {
        var text = new Lines(new() { ["Tasks_few"] = "{0} завдання: {1}", ["Tasks_other"] = "{0} завдання (інше): {1}" });
        using var _ = new CultureScope("uk-UA");

        Assert.Equal("3 завдання: Дім", text.Plural("Tasks", 3, "Дім"));
        Assert.Equal("1,5 завдання (інше): Дім", text.Plural("Tasks", 1.5m, "Дім"));
        Assert.Equal("7 завдання (інше): Дім", text.Plural("Tasks", 7, "Дім"));
    }

    private sealed class Lines(Dictionary<string, string> texts) : IStringLocalizer
    {
        public LocalizedString this[string name] => this[name, []];
        public LocalizedString this[string name, params object[] arguments] => texts.TryGetValue(name, out var text)
            ? new(name, string.Format(text, arguments)) : new(name, name, resourceNotFound: true);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => throw new NotSupportedException();
    }
}
