namespace DevInstance.DevCoreApp.Server.Database.Core.Data;

/// <summary>
/// Provider-agnostic seam that mints a fresh <see cref="ApplicationDbContext"/> bound to the
/// current scope's <see cref="IOperationContext"/> (so audit logging and organization query
/// filters stay correct). Each provider implements this by constructing its concrete context
/// subtype from built-once options plus the scoped operation context.
/// </summary>
public interface IAppDbContextFactory
{
    ApplicationDbContext CreateDbContext();

    /// <summary>
    /// Like <see cref="CreateDbContext"/>, but the returned context reads every organization's rows
    /// (<see cref="SystemScopeOperationContext"/>). Use <see cref="IQueryRepositoryFactory.CreateSystem"/>.
    /// </summary>
    ApplicationDbContext CreateSystemDbContext();
}
