using System.Text.Json;
using DevInstance.DevCoreApp.Server.Services.Core.Background.Requests;
using DevInstance.DevCoreApp.Server.Services.Core.ImportExport;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Shared.Model.Core.ImportExport;
using DevInstance.LogScope;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DevInstance.DevCoreApp.Server.Services.Core.Background.Tasks.Handlers;

public class ImportDataTaskHandler : IBackgroundTaskHandler
{
    public string TaskType => BackgroundTaskTypes.ImportData;

    private readonly IScopeLog log;

    public ImportDataTaskHandler(IScopeManager logManager)
    {
        log = logManager.CreateLogger(this);
    }

    public async Task HandleAsync(string payload, IServiceProvider scopedProvider, CancellationToken cancellationToken)
    {
        using var l = log.TraceScope();

        var request = JsonSerializer.Deserialize<ImportDataRequest>(payload)
            ?? throw new InvalidOperationException("Failed to deserialize import data request payload.");

        if (string.IsNullOrEmpty(request.SessionId))
            throw new InvalidOperationException("SessionId is required.");

        var repository = scopedProvider.GetRequiredService<IQueryRepository>();
        var sessionQuery = repository.GetImportSessionQuery(null!);
        var session = await sessionQuery.ByPublicId(request.SessionId).Select().FirstOrDefaultAsync(cancellationToken);

        if (session == null)
        {
            // Thrown, not logged: returning would mark the task Completed with nothing imported.
            throw new InvalidOperationException($"Import session {request.SessionId} not found in the task's organization.");
        }

        // Run the commit inside the session's organization. The worker already set the task's, which is
        // the same one; this keeps the import correct if a caller ever runs the handler differently.
        var operationContext = scopedProvider.GetRequiredService<BackgroundOperationContext>();
        if (session.OrganizationId != Guid.Empty)
        {
            operationContext.PrimaryOrganizationId = session.OrganizationId;
            operationContext.SetVisibleOrganizationIds([session.OrganizationId]);
        }

        try
        {
            // As the user who started it: an import may create users, and nobody may give more access than they have.
            if (session.CreatedById is { } createdById)
                await scopedProvider.GetRequiredService<IBackgroundUserSession>().ActAsAsync(createdById);

            var importExportService = scopedProvider.GetRequiredService<IImportExportService>();

            if (importExportService is ImportExportService concreteService)
            {
                await concreteService.CommitInternalAsync(session);
            }
            else
            {
                l.E($"Could not resolve ImportExportService for background commit.");
                session.Status = ImportSessionStatus.Failed;
                session.ErrorMessage = "Background import processing is not available in mock mode.";
                var updateQuery = repository.GetImportSessionQuery(null!);
                await updateQuery.UpdateAsync(session);
            }

            l.I($"Import session {request.SessionId} background processing completed.");
        }
        catch (Exception ex)
        {
            l.E($"Import session {request.SessionId} background processing failed: {ex.Message}");

            session.Status = ImportSessionStatus.Failed;
            session.ErrorMessage = ex.Message;
            var updateQuery = repository.GetImportSessionQuery(null!);
            await updateQuery.UpdateAsync(session);

            throw;
        }
    }
}
