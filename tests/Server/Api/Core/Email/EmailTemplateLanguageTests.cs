using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using Microsoft.AspNetCore.Hosting;
using Moq;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Email;

public class EmailTemplateLanguageTests
{
    private static readonly string Source = FindSource();

    private static string FindSource()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder.FullName, "src", "Server", "Api")))
        {
            folder = folder.Parent ?? throw new DirectoryNotFoundException("The repository root was not found.");
        }
        return Path.Combine(folder.FullName, "src");
    }

    private static EmailTemplateService Service() => new(new IScopeManagerMock(),
        Mock.Of<IWebHostEnvironment>(e => e.WebRootPath == Path.Combine(Source, "Server", "Api", "wwwroot")));

    [Theory]
    [InlineData(EmailTemplateName.Registration, "Complete Your Registration", "Завершіть реєстрацію")]
    [InlineData(EmailTemplateName.ConfirmEmail, "Confirm your email", "Підтвердьте електронну адресу")]
    [InlineData(EmailTemplateName.PasswordResetLink, "Reset your password", "Скидання пароля")]
    [InlineData(EmailTemplateName.PasswordResetCode, "Reset your password", "Скидання пароля")]
    public async Task Every_template_exists_in_both_languages_with_the_same_placeholders(string template, string english, string ukrainian)
    {
        var none = new Dictionary<string, string>();
        var en = await Service().RenderAsync(template, none, "en-US");
        var uk = await Service().RenderAsync(template, none, "uk-UA");

        Assert.Equal((english, ukrainian), (en.Subject, uk.Subject));
        Assert.Equal(en, await Service().RenderAsync(template, none));
        Assert.Equal(en, await Service().RenderAsync(template, none, "pl-PL")); // no such file: English, subject too
        Assert.NotEqual(en.Content, uk.Content);
        Assert.Equal(Placeholders(en.Content), Placeholders(uk.Content));
        Assert.DoesNotContain("'", uk.Content);
    }

    private static string[] Placeholders(string text) => Regex.Matches(text, @"\{\{\w+\}\}").Select(m => m.Value).Distinct().Order().ToArray();

    [Fact]
    public void The_server_and_both_clients_offer_the_same_languages()
    {
        string[] Languages(params string[] path)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine([Source, .. path])),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return json.RootElement.TryGetProperty("Languages", out var list) ? list.EnumerateArray().Select(l => l.GetString()!).ToArray() : [];
        }

        var server = Languages("Server", "Api", "appsettings.json");
        Assert.Equal(server, Languages("Client", "DevCoreApp.Client.Desktop", "wwwroot", "appsettings.json"));
        Assert.Equal(server, Languages("Client", "DevCoreApp.Client.Mobile", "wwwroot", "appsettings.json"));
    }
}
