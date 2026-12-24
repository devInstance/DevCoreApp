using DevInstance.DevCoreApp.Server.Database.Core.Data;
using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Integration.Tests.Infrastructure;

public sealed class TestOperationContext : IOperationContext
{
    public Guid? UserId { get; set; }
    public Guid? PrimaryOrganizationId { get; set; }
    public IReadOnlySet<Guid> VisibleOrganizationIds { get; set; } = new HashSet<Guid>();
    public string? IpAddress => "127.0.0.1";
    public string? CorrelationId => "integration-test";
}
