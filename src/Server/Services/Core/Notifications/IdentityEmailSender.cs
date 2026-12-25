using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Server.Services.Core.Background;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.Notifications.Templates;
using DevInstance.DevCoreApp.Server.Services.Core.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;

namespace DevInstance.DevCoreApp.Server.Services.Core.Notifications;

public class IdentityEmailSender : IEmailSender<ApplicationUser>
{
    private readonly IBackgroundWorker _backgroundWorker;
    private readonly IConfiguration _configuration;
    private readonly IEmailTemplateService _templateService;
    private readonly ILanguageService _languages;

    public IdentityEmailSender(IBackgroundWorker backgroundWorker, IConfiguration configuration, IEmailTemplateService templateService,
                               ILanguageService languages)
    {
        _backgroundWorker = backgroundWorker;
        _configuration = configuration;
        _templateService = templateService;
        _languages = languages;
    }

    public async Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink)
    {
        var result = await _templateService.RenderAsync(EmailTemplateName.ConfirmEmail, new Dictionary<string, string>
        {
            ["Link"] = confirmationLink
        }, await _languages.GetRecipientLanguageAsync(user.Id));

        QueueEmail(email, result, EmailTemplateName.ConfirmEmail);
    }

    public async Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink)
    {
        var result = await _templateService.RenderAsync(EmailTemplateName.PasswordResetLink, new Dictionary<string, string>
        {
            ["Link"] = resetLink
        }, await _languages.GetRecipientLanguageAsync(user.Id));

        QueueEmail(email, result, EmailTemplateName.PasswordResetLink);
    }

    public async Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode)
    {
        var result = await _templateService.RenderAsync(EmailTemplateName.PasswordResetCode, new Dictionary<string, string>
        {
            ["Code"] = resetCode
        }, await _languages.GetRecipientLanguageAsync(user.Id));

        QueueEmail(email, result, EmailTemplateName.PasswordResetCode);
    }

    private void QueueEmail(string toEmail, EmailTemplateResult result, string templateName)
    {
        var fromEmail = _configuration["EmailConfiguration:FromEmail"] ?? _configuration["EmailConfiguration:UserName"] ?? "noreply@example.com";
        var fromName = _configuration["EmailConfiguration:FromName"] ?? "DevCoreApp";

        var emailRequest = new EmailRequest
        {
            From = new EmailAddress { Name = fromName, Address = fromEmail },
            To = [new EmailAddress { Name = toEmail, Address = toEmail }],
            Subject = result.Subject,
            Content = result.Content,
            IsHtml = result.IsHtml,
            TemplateName = templateName
        };

        // No OrganizationId: this sender serves unauthenticated Identity flows
        // (confirmation, password reset), where no organization context exists. The task goes
        // to the root organization — see BackgroundRequestItem.OrganizationId.
        _backgroundWorker.Submit(new BackgroundRequestItem
        {
            RequestType = BackgroundRequestType.SendEmail,
            Content = emailRequest
        });
    }
}
