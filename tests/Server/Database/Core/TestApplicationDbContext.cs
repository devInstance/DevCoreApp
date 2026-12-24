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
/// Test DbContext that adds a TestScopedEntity DbSet and inherits the global query filters
/// from ApplicationDbContext.
/// </summary>
public class TestApplicationDbContext : ApplicationDbContext
{
    public DbSet<TestScopedEntity> TestScopedEntities { get; set; }

    public TestApplicationDbContext(DbContextOptions options, IOperationContext operationContext)
        : base(options, operationContext)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<TestScopedEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
        });
    }
}
