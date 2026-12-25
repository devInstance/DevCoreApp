namespace DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;

public interface IEmailTemplateService
{
    /// <summary>
    /// Renders a template. <paramref name="language"/> picks <c>name.uk-UA.html</c> over <c>name.html</c>; a
    /// template without that file is sent in English, subject included.
    /// </summary>
    Task<EmailTemplateResult> RenderAsync(string templateName, Dictionary<string, string> placeholders, string? language = null);
}
