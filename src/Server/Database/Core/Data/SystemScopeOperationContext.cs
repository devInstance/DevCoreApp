using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data;

/// <summary>
/// The current operation context with <see cref="IOperationContext.IsSystemScope"/> turned on; everything
/// else, including who is recorded in the audit log, comes from the wrapped context.
/// <para>
/// Only <see cref="IAppDbContextFactory.CreateSystemDbContext"/> implementations create it, for the one
/// context they return. The scope's own context is not changed, so system access ends with that unit of work.
/// </para>
/// </summary>
public sealed class SystemScopeOperationContext : IOperationContext
{
    private readonly IOperationContext _inner;

    public SystemScopeOperationContext(IOperationContext inner)
    {
        _inner = inner;
    }

    public bool IsSystemScope => true;

    public Guid? UserId => _inner.UserId;
    public Guid? PrimaryOrganizationId => _inner.PrimaryOrganizationId;
    public IReadOnlySet<Guid> VisibleOrganizationIds => _inner.VisibleOrganizationIds;
    public string? IpAddress => _inner.IpAddress;
    public string? CorrelationId => _inner.CorrelationId;
}
