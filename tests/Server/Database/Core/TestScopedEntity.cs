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
/// A sample entity implementing IOrganizationScoped for testing the global query filter.
/// </summary>
public class TestScopedEntity : DatabaseObject, IOrganizationScoped
{
    public string Title { get; set; } = string.Empty;
    public Guid OrganizationId { get; set; }
}
