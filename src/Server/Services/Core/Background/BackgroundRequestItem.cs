
namespace DevInstance.DevCoreApp.Server.Services.Core.Background;

public enum BackgroundRequestType
{
    SendEmail,
    ImportData,
    DeliverWebhook,

    /// <summary>A product's own task: <see cref="BackgroundRequestItem.TaskType"/> says which.</summary>
    Custom
}

public class BackgroundRequestItem
{
    public BackgroundRequestType RequestType { get; set; }

    public object Content { get; set; }

    /// <summary>
    /// For <see cref="BackgroundRequestType.Custom"/>: the <c>IBackgroundTaskHandler.TaskType</c> that runs it.
    /// Prefix it with the feature, e.g. "Invoices.SendReminders".
    /// </summary>
    public string? TaskType { get; set; }

    /// <summary>Attempts before the task counts as failed. Default: by type, 3 for custom tasks.</summary>
    public int? MaxRetries { get; set; }

    /// <summary>For custom tasks: the record the task works on, as "Entity:publicId".</summary>
    public string? ResultReference { get; set; }

    /// <summary>
    /// Organization the submitting user was acting in, carried onto the persisted
    /// <c>BackgroundTask</c> row.
    /// <para>
    /// <c>BackgroundTask</c> is <c>IOrganizationScoped</c> with a non-nullable column, and
    /// <c>BackgroundWorker.SubmitAsync</c> builds the row inside a fresh DI scope whose operation
    /// context has been reset — so no ambient organization is available at that point. Callers that
    /// know their organization must set this, or their users will not see the job.
    /// </para>
    /// <para>
    /// Null is for submissions made before anyone is signed in — account confirmation and
    /// password-reset mail. The task then belongs to the root organization; no task is ever stored
    /// without one.
    /// </para>
    /// </summary>
    public Guid? OrganizationId { get; set; }
}
