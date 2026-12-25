using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using DevInstance.BlazorToolkit.Http;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Client.Services.Core.Api;
using DevInstance.DevCoreApp.Client.Services.Core.Localization;
using DevInstance.DevCoreApp.Client.Services.Core.Time;
using DevInstance.DevCoreApp.Shared.Model.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Account;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core.Localization;

[Collection(LanguageCollection.Name)]
public class TranslationTests
{
    private static readonly ServiceProvider Services = new ServiceCollection().AddLogging().AddLocalization().AddOptions()
        .AddSingleton<ErrorTranslator>().BuildServiceProvider();

    private static async Task<HttpResponseMessage> SendAsync(Func<HttpResponseMessage> server)
    {
        var handler = new ErrorTranslationHandler(Services.GetRequiredService<ErrorTranslator>()) { InnerHandler = new Server(server) };
        return await new HttpClient(handler).GetAsync("https://api.test/", TestContext.Current.CancellationToken);
    }

    private static HttpResponseMessage Error(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<ServiceActionError> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ServiceActionError>(TestContext.Current.CancellationToken))!;

    [Theory]
    [InlineData("uk-UA", "Пароль закороткий. Мінімальна довжина: 6. Пароль має містити цифру.")]
    [InlineData("en-US", "server text")]
    public async Task A_coded_error_is_shown_in_the_users_language(string culture, string expected)
    {
        using var _ = new CultureScope(culture);
        var error = await ReadAsync(await SendAsync(() => Error(HttpStatusCode.BadRequest,
            """{"errorType":3,"message":"server text","propertyName":"Password","details":[{"code":"Identity.PasswordTooShort","args":["6"]},{"code":"Identity.PasswordRequiresDigit","args":[]}]}""")));

        Assert.Equal((expected, "Password", ServiceActionErrorType.Validation), (error.Message, error.PropertyName, error.ErrorType));
    }

    [Theory]
    [InlineData("""{"errorType":2,"message":"server text"}""")]
    [InlineData("""{"errorType":2,"message":"server text","details":[{"code":"Unknown.Code","args":[]}]}""")]
    [InlineData("""{"errorType":2,"message":"server text","details":"odd"}""")]
    public async Task An_error_without_a_known_code_keeps_the_servers_message(string body)
    {
        using var _ = new CultureScope("uk-UA");
        Assert.Equal("server text", (await ReadAsync(await SendAsync(() => Error(HttpStatusCode.NotFound, body)))).Message);
    }

    [Fact]
    public async Task An_unreachable_server_is_reported_in_the_users_language()
    {
        using var _ = new CultureScope("uk-UA");
        const string expected = "Не вдалося зв’язатися із сервером. Спробуйте ще раз.";

        Assert.Equal(expected, (await Assert.ThrowsAsync<HttpRequestException>(() => SendAsync(() => throw new HttpRequestException("Failed to fetch")))).Message);
        Assert.Equal(expected, (await ReadAsync(await SendAsync(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)))).Message);
    }

    [Theory]
    [InlineData("uk-UA", "Заповніть це поле.|Кількість символів: від 6 до 100.|Паролі не збігаються.")]
    [InlineData("en-US", "The Email field is required.|The Password must be at least 6 and at max 100 characters long.|The password and confirmation password do not match.")]
    public void Form_validation_is_translated(string culture, string expected)
    {
        using var _ = new CultureScope(culture);
        var model = new RegisterParameters { Password = "abc", ConfirmPassword = "x" };
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        var localizer = Services.GetRequiredService<IStringLocalizer<ValidationMessages>>();

        Assert.Equal(expected, string.Join("|", results.Select(r => LocalizedValidator.GetMessage(localizer, model, r.MemberNames.First(), r))));
    }

    [Theory]
    [InlineData("en-US", "9/25/2026 5:30 PM", "1.5")]
    [InlineData("uk-UA", "25.09.2026 17:30", "1,5")]
    public void Dates_and_numbers_are_shown_in_the_users_format(string culture, string date, string number)
    {
        using var _ = new CultureScope(culture);
        var time = new LocalTimeService();
        time.SetTimeZone("UTC");

        // ICU puts a narrow no-break space before PM.
        Assert.Equal(date, time.Format(new DateTime(2026, 9, 25, 17, 30, 0, DateTimeKind.Utc)).Replace('\u202f', ' '));
        Assert.Equal(number, 1.5m.ToString());
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("uk-UA")]
    public void A_query_is_the_same_in_every_language(string culture)
    {
        using var _ = new CultureScope(culture);
        var uri = new HttpApiContextFactory(null!).Create<EmailLogItem>(new HttpClient(), "api/x").Get()
            .Query(new Filter { Amount = 1234.5m, Ratio = 0.25, From = new DateTime(2026, 9, 25, 14, 30, 0, DateTimeKind.Utc) }).Uri;

        Assert.Contains("amount=1234.5&", uri);
        Assert.Contains("ratio=0.25&", uri);
        Assert.Contains("from=2026-09-25T14%3A30%3A00.0000000Z", uri);
    }

    private sealed class Filter
    {
        public decimal Amount { get; set; }
        public double Ratio { get; set; }
        public DateTime From { get; set; }
    }

    private sealed class Server(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer());
    }
}
