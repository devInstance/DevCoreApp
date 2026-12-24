using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DevInstance.DevCoreApp.Server.Database.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class ExcludeSecretsFromAuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The trigger copied whole AspNetUsers rows, password hash included: it does not know [AuditExclude].
            migrationBuilder.CreateAuditTriggerFunction();

            // Take the same values out of rows written before. Only AuditLogs changes; the rows stay, and the
            // hashes and secrets in their own tables are not touched.
            migrationBuilder.RemoveFromAuditLog("AspNetUsers", "PasswordHash", "SecurityStamp");
            migrationBuilder.RemoveFromAuditLog("RefreshTokens", "TokenHash", "ReplacedByTokenHash");
            migrationBuilder.RemoveFromAuditLog("ApiKeys", "KeyHash");
            migrationBuilder.RemoveFromAuditLog("WebhookSubscriptions", "Secret");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty: the removed values cannot be restored, and the old function would copy them again.
        }
    }
}
