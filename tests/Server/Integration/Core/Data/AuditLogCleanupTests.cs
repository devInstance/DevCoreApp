using DevInstance.DevCoreApp.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Text.Json;
using Xunit;

namespace DevInstance.DevCoreApp.Integration.Tests.Core.Data;

/// <summary>
/// The <c>ExcludeSecretsFromAuditLog</c> migration on a database that already has rows. Alone in its class: it runs migrations on
/// the class's database.
/// </summary>
public class AuditLogCleanupTests : IClassFixture<PostgresDatabase>
{
    private const string Before = "20261224200559_AddAccessTokensAndMcpOAuth";
    private readonly PostgresDatabase _pg;

    public AuditLogCleanupTests(PostgresDatabase pg)
    {
        _pg = pg;
        _pg.EnsureReady();
    }

    [Fact]
    public async Task Migration_cleans_old_audit_rows_and_leaves_the_secrets_themselves()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = _pg.CreateContext();
        await db.GetService<IMigrator>().MigrateAsync(Before, token);

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "AspNetUsers" ("Id", "UserName", "PasswordHash", "SecurityStamp", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES (gen_random_uuid(), 'old', 'live-hash', 'live-stamp', false, false, false, false, 0);
            INSERT INTO "AuditLogs" ("Id", "TableName", "RecordId", "Action", "OldValues", "NewValues", "ChangedAt", "Source") VALUES
              (gen_random_uuid(), 'AspNetUsers', 'u', 1, '{{"UserName":"a","PasswordHash":"x"}}', '{{"UserName":"b","PasswordHash":"y","SecurityStamp":"z"}}', now(), 1),
              (gen_random_uuid(), 'RefreshTokens', 'r', 0, NULL, '{{"Id":"1","TokenHash":"x","ReplacedByTokenHash":null}}', now(), 0),
              (gen_random_uuid(), 'ApiKeys', 'k', 2, '{{"Name":"ci","KeyHash":"x"}}', NULL, now(), 0),
              (gen_random_uuid(), 'WebhookSubscriptions', 'w', 0, NULL, '{{"Url":"u","Secret":"x"}}', now(), 0),
              (gen_random_uuid(), 'Products', 'p', 0, NULL, '{{"Secret":"other table"}}', now(), 0);
            """, token);

        await db.Database.MigrateAsync(token);

        var rows = await db.AuditLogs.AsNoTracking().Where(a => a.RecordId.Length == 1).ToDictionaryAsync(a => a.RecordId, token);
        AssertKeys(rows["u"].OldValues, "UserName");
        AssertKeys(rows["u"].NewValues, "UserName");
        AssertKeys(rows["r"].NewValues, "Id");
        Assert.Null(rows["r"].OldValues);
        AssertKeys(rows["k"].OldValues, "Name");
        AssertKeys(rows["w"].NewValues, "Url");
        Assert.Equal("""{"Secret":"other table"}""", rows["p"].NewValues);

        var user = await db.Users.AsNoTracking().SingleAsync(u => u.UserName == "old", token);
        Assert.Equal(("live-hash", "live-stamp"), (user.PasswordHash, user.SecurityStamp));
        var written = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.RecordId == user.Id.ToString(), token);
        Assert.DoesNotContain("live-", written.NewValues);
    }

    private static void AssertKeys(string? json, params string[] keys) =>
        Assert.Equal(keys, JsonDocument.Parse(json!).RootElement.EnumerateObject().Select(p => p.Name));
}
