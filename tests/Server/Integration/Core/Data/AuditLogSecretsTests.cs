using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;
using Microsoft.EntityFrameworkCore;
using System.Reflection;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Data;

/// <summary>Hashes and secrets stay out of <c>AuditLogs</c>, also when a database trigger writes the row.</summary>
public class AuditLogSecretsTests : IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _pg;

    public AuditLogSecretsTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Trigger_leaves_out_password_hash_and_security_stamp()
    {
        await using var db = _pg.CreateContext();
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "audit", PasswordHash = "hash-one", SecurityStamp = "stamp-one" };
        db.Users.Add(user);
        await db.SaveChangesAsync(Token);
        user.PasswordHash = "hash-two";
        await db.SaveChangesAsync(Token);
        db.Users.Remove(user);
        await db.SaveChangesAsync(Token);

        var rows = await db.AuditLogs.AsNoTracking()
            .Where(a => a.TableName == "AspNetUsers" && a.RecordId == user.Id.ToString() && a.Source == AuditSource.Database)
            .ToListAsync(Token);

        Assert.Equal([AuditAction.Insert, AuditAction.Update, AuditAction.Delete], rows.Select(r => r.Action).Order());
        Assert.All(rows, r => Assert.Contains("\"UserName\"", r.OldValues ?? r.NewValues));
        Assert.All(rows, r => Assert.DoesNotMatch("PasswordHash|SecurityStamp|hash-|stamp-", r.OldValues + r.NewValues));
    }

    [Fact]
    public async Task Trigger_function_lists_every_excluded_column_of_its_tables()
    {
        await using var db = _pg.CreateContext();
        var tables = await db.Database.SqlQueryRaw<string>("""
            SELECT c.relname::text AS "Value" FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid
            JOIN pg_proc p ON p.oid = t.tgfoid WHERE p.proname = 'audit_trigger_function'
            """).ToListAsync(Token);
        var function = (await db.Database.SqlQueryRaw<string>(
            """SELECT prosrc AS "Value" FROM pg_proc WHERE proname = 'audit_trigger_function'""").ToListAsync(Token)).Single();

        var columns = db.Model.GetEntityTypes().Where(e => tables.Contains(e.GetTableName()!))
            .SelectMany(e => e.GetProperties())
            .Where(p => p.PropertyInfo?.GetCustomAttribute<AuditExcludeAttribute>(true) != null)
            .Select(p => p.GetColumnName()).ToList();

        Assert.Contains("PasswordHash", columns);
        Assert.All(columns, c => Assert.Contains($"'{c}'", function));
    }

    [Fact]
    public async Task Sensitive_setting_value_is_left_out()
    {
        await using var db = _pg.CreateContext();
        var setting = new Setting { Id = Guid.NewGuid(), Category = "Test", Key = "Secret", Value = "\"value-one\"", IsSensitive = true };
        var plain = new Setting { Id = Guid.NewGuid(), Category = "Test", Key = "Plain", Value = "\"value-plain\"" };
        db.AddRange(setting, plain);
        await db.SaveChangesAsync(Token);
        setting.Value = "\"value-two\"";
        await db.SaveChangesAsync(Token);
        setting.IsSensitive = false;
        setting.Value = "\"value-three\"";
        await db.SaveChangesAsync(Token);

        var rows = await db.AuditLogs.AsNoTracking().Where(a => a.TableName == "Settings").ToListAsync(Token);
        Assert.Contains("value-plain", rows.Single(r => r.RecordId == plain.Id.ToString()).NewValues);
        var secret = rows.Where(r => r.RecordId == setting.Id.ToString()).ToList();
        Assert.NotEmpty(secret);
        Assert.All(secret, r => Assert.DoesNotContain("value-", r.OldValues + r.NewValues));
    }
}
