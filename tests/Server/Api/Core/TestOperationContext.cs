#nullable enable

using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Postgres.Data;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Server.Tests.Core;

/// <summary>
/// The ambient operation context. Set <see cref="PrimaryOrganizationId"/> and
/// <see cref="VisibleOrganizationIds"/> together — the organization query filter is fail-open on an
/// empty visible set, so a test that forgets would silently pass against unfiltered data.
/// </summary>
public sealed class TestOperationContext : IOperationContext
{
    public Guid? UserId { get; set; }
    public Guid? PrimaryOrganizationId { get; set; }
    public IReadOnlySet<Guid> VisibleOrganizationIds { get; set; } = new HashSet<Guid>();
    public string? IpAddress { get; set; }
    public string? CorrelationId { get; set; }

    public void ScopeTo(Guid organizationId)
    {
        PrimaryOrganizationId = organizationId;
        VisibleOrganizationIds = new HashSet<Guid> { organizationId };
    }
}
