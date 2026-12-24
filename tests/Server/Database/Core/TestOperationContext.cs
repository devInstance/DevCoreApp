using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using Microsoft.EntityFrameworkCore;
using Xunit;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Tests.Server.Database.Core;

/// <summary>
/// Mutable IOperationContext for tests.
/// </summary>
public class TestOperationContext : IOperationContext
{
    public Guid? UserId { get; set; }
    public Guid? PrimaryOrganizationId { get; set; }
    public IReadOnlySet<Guid> VisibleOrganizationIds { get; set; } = new HashSet<Guid>();
    public string? IpAddress { get; set; }
    public string? CorrelationId { get; set; }
}
