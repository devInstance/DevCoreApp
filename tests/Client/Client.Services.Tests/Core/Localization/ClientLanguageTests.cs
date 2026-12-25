using System.Globalization;
using DevInstance.DevCoreApp.Client.Services.Core.Localization;
using DevInstance.DevCoreApp.Shared.Model.Core.Localization;
using Xunit;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core.Localization;

[Collection(LanguageCollection.Name)]
public class ClientLanguageTests
{
    private static readonly SupportedLanguages Both = new(["en-US", "uk-UA"]);

    [Theory]
    [InlineData("uk-UA", new[] { "en-US" }, "uk-UA")]         // cached before browser
    [InlineData(null, new[] { "uk" }, "uk-UA")]
    [InlineData(null, new[] { "de-DE", "uk-UA", "en" }, "uk-UA")]
    [InlineData(null, new[] { "en-GB", "uk" }, "en-US")]
    [InlineData(null, new[] { "de-DE" }, "en-US")]
    [InlineData("pl-PL", new[] { "uk-UA" }, "uk-UA")]         // cached one is no longer supported
    [InlineData(null, new string[0], "en-US")]
    public async Task The_page_starts_in_the_cached_language_then_the_browsers_then_English(string? cached, string[] browser, string expected)
    {
        using var _ = new CultureScope("en-US");
        var storage = new FakeLanguageStorage { Cached = cached, Browser = browser };
        var language = new ClientLanguage(Both, storage);

        await language.InitializeAsync();

        Assert.Equal((expected, expected), (language.Current, storage.Document));
        Assert.Equal((expected, expected), (CultureInfo.DefaultThreadCurrentCulture?.Name, CultureInfo.DefaultThreadCurrentUICulture?.Name));
    }

    [Theory]
    [InlineData("uk-UA", "uk-UA", 1)]
    [InlineData("en-US", "en-US", 0)]
    [InlineData("pl-PL", "en-US", 0)] // saved, but no longer supported
    [InlineData(null, "en-US", 0)]
    public async Task The_saved_language_wins_and_reloads_the_page_once(string? saved, string expected, int reloads)
    {
        using var _ = new CultureScope("en-US");
        var storage = new FakeLanguageStorage { Cached = "en-US", Browser = ["en-US"] };
        var language = new ClientLanguage(Both, storage);
        await language.InitializeAsync();

        await language.ApplySavedAsync(saved);
        Assert.Equal((expected, reloads), (storage.Cached, storage.Reloads));

        var reloaded = new ClientLanguage(Both, storage);
        await reloaded.InitializeAsync();
        await reloaded.ApplySavedAsync(saved);
        Assert.Equal((expected, reloads), (reloaded.Current, storage.Reloads));
    }

    [Fact]
    public async Task A_browser_that_keeps_nothing_does_not_reload_forever()
    {
        using var _ = new CultureScope("en-US");
        var storage = new FakeLanguageStorage { Forgets = true };
        var language = new ClientLanguage(Both, storage);
        await language.InitializeAsync();

        await language.ApplySavedAsync("uk-UA");

        Assert.Equal(0, storage.Reloads);
    }

    [Fact]
    public async Task An_English_only_product_keeps_the_browsers_formats_and_no_translations()
    {
        using var _ = new CultureScope("uk-UA");
        var storage = new FakeLanguageStorage { Cached = "uk-UA", Browser = ["uk-UA"] };
        var language = new ClientLanguage(new SupportedLanguages(), storage);

        await language.InitializeAsync();
        await language.ApplySavedAsync("uk-UA");

        Assert.Equal((null, "en-US"), (CultureInfo.DefaultThreadCurrentCulture?.Name, CultureInfo.DefaultThreadCurrentUICulture?.Name));
        Assert.Equal((null, 0), (storage.Document, storage.Reloads));
        Assert.False(language.Supported.HasChoice);
    }

    [Fact]
    public void Languages_are_named_in_their_own_language() =>
        Assert.Equal(["English (US)", "Українська"], Both.Codes.Select(SupportedLanguages.NameOf));
}
