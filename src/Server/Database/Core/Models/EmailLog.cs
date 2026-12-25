using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;
using System;

namespace DevInstance.DevCoreApp.Server.Database.Core.Models;

public enum EmailLogStatus
{
    Queued = 0,
    Sent = 1,
    Failed = 2
}

public class EmailLog : DatabaseEntityObject, IOptionallyOrganizationScoped
{
    /// <summary>
    /// The organization the email was sent for. Null for mail of the installation itself, such as password
    /// resets, and for rows written before the column existed.
    /// </summary>
    public Guid? OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    public string ToAddress { get; set; } = string.Empty;
    public string ToName { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    /// <summary>Can hold an invitation or password-reset link, so it stays out of the audit log.</summary>
    [AuditExclude]
    public string Content { get; set; } = string.Empty;
    public bool IsHtml { get; set; }
    public EmailLogStatus Status { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ProviderMessageId { get; set; }
    public DateTime ScheduledDate { get; set; }
    public DateTime? SentDate { get; set; }
    public DateTime? OpenedDate { get; set; }
    public string? TemplateName { get; set; }
}
