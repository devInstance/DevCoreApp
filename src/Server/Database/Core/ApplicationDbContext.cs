using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Database.Core.Models.BackgroundTasks;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Files;
using DevInstance.DevCoreApp.Server.Database.Core.Models.ImportExport;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Notifications;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Webhooks;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DevInstance.DevCoreApp.Server.Database.Core;

public abstract partial class ApplicationDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>, IDataProtectionKeyContext
{
    private static readonly IReadOnlySet<Guid> NoOrganizations = new HashSet<Guid>();

    private readonly IOperationContext _operationContext;

    // Read by the organization query filter; EF evaluates them for every query of this instance.
    private bool IsSystemScope => _operationContext.IsSystemScope;
    private IReadOnlySet<Guid> VisibleOrganizationIds => _operationContext.VisibleOrganizationIds ?? NoOrganizations;

    public DbSet<UserProfile> UserProfiles { get; set; }
    public DbSet<GridProfile> GridProfiles { get; set; }
    public DbSet<EmailLog> EmailLogs { get; set; }
    public DbSet<Organization> Organizations { get; set; }
    public DbSet<Tenant> Tenants { get; set; }
    public DbSet<UserOrganization> UserOrganizations { get; set; }
    public DbSet<AuditLog> AuditLogs { get; set; }
    public DbSet<Permission> Permissions { get; set; }
    public DbSet<RolePermission> RolePermissions { get; set; }
    public DbSet<UserPermissionOverride> UserPermissionOverrides { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }
    public DbSet<UserLoginHistory> UserLoginHistories { get; set; }
    public DbSet<Setting> Settings { get; set; }
    public DbSet<ApplicationLog> ApplicationLogs { get; set; }
    public DbSet<BackgroundTask> BackgroundTasks { get; set; }
    public DbSet<BackgroundTaskLog> BackgroundTaskLogs { get; set; }
    public DbSet<NotificationTemplate> NotificationTemplates { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<UserNotificationPreference> UserNotificationPreferences { get; set; }
    public DbSet<FileRecord> FileRecords { get; set; }
    public DbSet<ImportSession> ImportSessions { get; set; }
    public DbSet<FeatureFlag> FeatureFlags { get; set; }
    public DbSet<ApiKey> ApiKeys { get; set; }
    public DbSet<PersonalAccessToken> PersonalAccessTokens { get; set; }
    public DbSet<OAuthClient> OAuthClients { get; set; }
    public DbSet<OAuthAuthorizationRequest> OAuthAuthorizationRequests { get; set; }
    public DbSet<OAuthGrant> OAuthGrants { get; set; }
    public DbSet<OAuthToken> OAuthTokens { get; set; }
    public DbSet<WebhookSubscription> WebhookSubscriptions { get; set; }
    public DbSet<WebhookDelivery> WebhookDeliveries { get; set; }
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; }

    public ApplicationDbContext(DbContextOptions options, IOperationContext operationContext)
            : base(options)
    {
        _operationContext = operationContext;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.AddInterceptors(
            new AuditInterceptor(_operationContext),
            new OrganizationStampInterceptor(_operationContext));
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<UserProfile>(entity =>
        {
            entity.Property(up => up.ProfilePicture)
                .HasColumnType("bytea");

            entity.Property(up => up.ProfilePictureThumbnail)
                .HasColumnType("bytea");

            // Ignore self-referencing CreatedBy/UpdatedBy navigation properties.
            // UserProfile inherits these from DatabaseEntityObject, but since they
            // point back to UserProfile, EF Core cannot determine the dependent side.
            // These columns don't exist in the UserProfiles table.
            entity.Ignore(up => up.CreatedBy);
            entity.Ignore(up => up.UpdatedBy);
            entity.Ignore(up => up.CreatedById);
            entity.Ignore(up => up.UpdatedById);
        });

        builder.Entity<GridProfile>()
            .HasIndex(g => new { g.UserProfileId, g.GridName, g.ProfileName })
            .IsUnique();

        builder.Entity<Organization>(entity =>
        {
            entity.HasOne(o => o.Parent)
                .WithMany(o => o.Children)
                .HasForeignKey(o => o.ParentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(o => o.Path);
            entity.HasIndex(o => o.Code);
            entity.HasIndex(o => o.ParentId);
        });

        builder.Entity<Tenant>(entity =>
        {
            entity.HasOne(t => t.RootOrganization)
                .WithOne()
                .HasForeignKey<Tenant>(t => t.RootOrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(t => t.Subdomain)
                .IsUnique();
        });

        builder.Entity<UserOrganization>(entity =>
        {
            entity.HasOne(uo => uo.User)
                .WithMany(u => u.UserOrganizations)
                .HasForeignKey(uo => uo.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(uo => uo.Organization)
                .WithMany()
                .HasForeignKey(uo => uo.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(uo => new { uo.UserId, uo.OrganizationId })
                .IsUnique();
        });

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.HasOne(u => u.PrimaryOrganization)
                .WithMany()
                .HasForeignKey(u => u.PrimaryOrganizationId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Permission>(entity =>
        {
            entity.HasIndex(p => p.Key)
                .IsUnique();

            entity.HasIndex(p => new { p.Module, p.Entity, p.Action })
                .IsUnique();
        });

        builder.Entity<RolePermission>(entity =>
        {
            entity.HasKey(rp => new { rp.RoleId, rp.PermissionId });

            entity.HasOne(rp => rp.Role)
                .WithMany()
                .HasForeignKey(rp => rp.RoleId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(rp => rp.Permission)
                .WithMany(p => p.RolePermissions)
                .HasForeignKey(rp => rp.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserPermissionOverride>(entity =>
        {
            entity.HasOne(upo => upo.User)
                .WithMany()
                .HasForeignKey(upo => upo.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(upo => upo.Permission)
                .WithMany(p => p.UserPermissionOverrides)
                .HasForeignKey(upo => upo.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(upo => new { upo.UserId, upo.PermissionId })
                .IsUnique();
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasOne(rt => rt.User)
                .WithMany()
                .HasForeignKey(rt => rt.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(rt => rt.TokenHash)
                .IsUnique();

            entity.HasIndex(rt => rt.UserId);

            entity.HasIndex(rt => rt.ExpiresAt);
        });

        builder.Entity<UserLoginHistory>(entity =>
        {
            entity.HasOne(ulh => ulh.User)
                .WithMany()
                .HasForeignKey(ulh => ulh.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(ulh => ulh.UserId);

            entity.HasIndex(ulh => ulh.LoginAt);
        });

        builder.Entity<Setting>(entity =>
        {
            entity.HasOne(s => s.Tenant)
                .WithMany()
                .HasForeignKey(s => s.TenantId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(s => s.Organization)
                .WithMany()
                .HasForeignKey(s => s.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(s => new { s.TenantId, s.OrganizationId, s.UserId, s.Category, s.Key })
                .IsUnique();

            entity.HasIndex(s => s.Category);
        });

        builder.Entity<ApplicationLog>(entity =>
        {
            entity.Property(al => al.Properties)
                .HasColumnType("jsonb");

            entity.HasIndex(al => al.Timestamp);

            entity.HasIndex(al => al.Level);

            entity.HasIndex(al => al.CorrelationId);

            entity.HasIndex(al => al.UserId);
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.HasIndex(a => new { a.TableName, a.RecordId, a.ChangedAt });
        });

        builder.Entity<BackgroundTask>(entity =>
        {
            entity.Property(bt => bt.Payload)
                .HasColumnType("jsonb");

            entity.HasOne(bt => bt.CreatedBy)
                .WithMany()
                .HasForeignKey(bt => bt.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(bt => bt.Organization)
                .WithMany()
                .HasForeignKey(bt => bt.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(bt => bt.Status);
            entity.HasIndex(bt => bt.TaskType);
            entity.HasIndex(bt => bt.ScheduledAt);
            entity.HasIndex(bt => bt.OrganizationId);
        });

        builder.Entity<BackgroundTaskLog>(entity =>
        {
            entity.HasOne(btl => btl.BackgroundTask)
                .WithMany()
                .HasForeignKey(btl => btl.BackgroundTaskId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(btl => btl.BackgroundTaskId);
        });

        builder.Entity<NotificationTemplate>(entity =>
        {
            entity.HasIndex(nt => nt.Name)
                .IsUnique();
        });

        builder.Entity<Notification>(entity =>
        {
            entity.HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(n => n.Organization)
                .WithMany()
                .HasForeignKey(n => n.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(n => n.UserProfileId);
            entity.HasIndex(n => n.IsRead);
            entity.HasIndex(n => n.CreateDate);
            entity.HasIndex(n => n.GroupKey);
            entity.HasIndex(n => n.OrganizationId);
        });

        builder.Entity<UserNotificationPreference>(entity =>
        {
            entity.HasOne(p => p.User)
                .WithMany()
                .HasForeignKey(p => p.UserProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(p => p.Organization)
                .WithMany()
                .HasForeignKey(p => p.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(p => new { p.UserProfileId, p.NotificationCategory })
                .IsUnique();

            entity.HasIndex(p => p.OrganizationId);
        });

        builder.Entity<FileRecord>(entity =>
        {
            entity.HasOne(fr => fr.CreatedBy)
                .WithMany()
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(fr => fr.UpdatedBy)
                .WithMany()
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(fr => fr.Organization)
                .WithMany()
                .HasForeignKey(fr => fr.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(fr => fr.OrganizationId);
            entity.HasIndex(fr => new { fr.EntityType, fr.EntityId });
            entity.HasIndex(fr => fr.StorageProvider);
        });

        builder.Entity<ImportSession>(entity =>
        {
            entity.Property(s => s.ColumnMappingJson)
                .HasColumnType("jsonb");

            entity.Property(s => s.ValidationResultJson)
                .HasColumnType("jsonb");

            entity.HasOne(s => s.CreatedBy)
                .WithMany()
                .HasForeignKey(s => s.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Organization)
                .WithMany()
                .HasForeignKey(s => s.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(s => s.EntityType);
            entity.HasIndex(s => s.Status);
            entity.HasIndex(s => s.OrganizationId);
        });

        builder.Entity<FeatureFlag>(entity =>
        {
            entity.Property(ff => ff.AllowedUsers)
                .HasColumnType("jsonb");

            entity.HasOne(ff => ff.Organization)
                .WithMany()
                .HasForeignKey(ff => ff.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(ff => new { ff.Name, ff.OrganizationId })
                .IsUnique();

            entity.HasIndex(ff => ff.Name);
        });

        builder.Entity<EmailLog>(entity =>
        {
            entity.HasOne(el => el.Organization)
                .WithMany()
                .HasForeignKey(el => el.OrganizationId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ApiKey>(entity =>
        {
            entity.Property(ak => ak.Scopes)
                .HasColumnType("jsonb");

            entity.HasOne<UserProfile>(ak => ak.CreatedBy)
                .WithMany()
                .HasForeignKey(ak => ak.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(ak => ak.Organization)
                .WithMany()
                .HasForeignKey(ak => ak.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(ak => ak.KeyHash)
                .IsUnique();

            entity.HasIndex(ak => ak.Prefix);
        });

        builder.Entity<PersonalAccessToken>(entity =>
        {
            entity.Property(t => t.Name).HasMaxLength(100).IsRequired();
            entity.Property(t => t.Prefix).HasMaxLength(16).IsRequired();
            entity.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();

            // Authentication looks a token up by its hash on every MCP request.
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.HasIndex(t => t.UserProfileId);

            entity.HasOne(t => t.UserProfile)
                .WithMany()
                .HasForeignKey(t => t.UserProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(t => t.Organization)
                .WithMany()
                .HasForeignKey(t => t.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(t => t.RevokedBy)
                .WithMany()
                .HasForeignKey(t => t.RevokedById)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // OAuth for MCP clients (docs/Mcp.md). None of these tables gets a database audit
        // trigger: it would copy token and code hashes into AuditLogs.
        builder.Entity<OAuthClient>(entity =>
        {
            entity.Property(c => c.ClientId).HasMaxLength(64).IsRequired();
            entity.Property(c => c.ClientName).HasMaxLength(100).IsRequired();
            entity.Property(c => c.ClientUri).HasMaxLength(500);
            entity.Property(c => c.TokenEndpointAuthMethod).HasMaxLength(32).IsRequired();
            entity.Property(c => c.ClientSecretHash).HasMaxLength(64);
            entity.HasIndex(c => c.ClientId).IsUnique();
        });

        builder.Entity<OAuthAuthorizationRequest>(entity =>
        {
            entity.Property(r => r.RedirectUri).HasMaxLength(2000).IsRequired();
            entity.Property(r => r.State).HasMaxLength(2000);
            entity.Property(r => r.CodeChallenge).HasMaxLength(128).IsRequired();
            entity.Property(r => r.Scope).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Resource).HasMaxLength(2000);
            entity.Property(r => r.CodeHash).HasMaxLength(64);

            // The token endpoint finds the request by the code it was given.
            entity.HasIndex(r => r.CodeHash).IsUnique();
            entity.HasIndex(r => r.ExpiresAt);

            entity.HasOne(r => r.OAuthClient)
                .WithMany()
                .HasForeignKey(r => r.OAuthClientId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.UserProfile)
                .WithMany()
                .HasForeignKey(r => r.UserProfileId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<OAuthGrant>(entity =>
        {
            entity.Property(g => g.Scope).HasMaxLength(200).IsRequired();
            entity.HasIndex(g => g.UserProfileId);

            entity.HasOne(g => g.OAuthClient)
                .WithMany()
                .HasForeignKey(g => g.OAuthClientId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(g => g.UserProfile)
                .WithMany()
                .HasForeignKey(g => g.UserProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(g => g.Organization)
                .WithMany()
                .HasForeignKey(g => g.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(g => g.RevokedBy)
                .WithMany()
                .HasForeignKey(g => g.RevokedById)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<OAuthToken>(entity =>
        {
            entity.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();

            // Every MCP request with an OAuth token looks it up by hash.
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.HasIndex(t => t.OAuthGrantId);
            entity.HasIndex(t => t.ExpiresAt);

            entity.HasOne(t => t.OAuthGrant)
                .WithMany()
                .HasForeignKey(t => t.OAuthGrantId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(t => t.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WebhookSubscription>(entity =>
        {
            entity.HasOne(ws => ws.CreatedBy)
                .WithMany()
                .HasForeignKey(ws => ws.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(ws => ws.Organization)
                .WithMany()
                .HasForeignKey(ws => ws.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(ws => ws.EventType);
            entity.HasIndex(ws => new { ws.EventType, ws.IsActive });
        });

        builder.Entity<WebhookDelivery>(entity =>
        {
            entity.Property(wd => wd.Payload)
                .HasColumnType("jsonb");

            entity.HasOne(wd => wd.Subscription)
                .WithMany()
                .HasForeignKey(wd => wd.SubscriptionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(wd => wd.SubscriptionId);
            entity.HasIndex(wd => wd.Status);
            entity.HasIndex(wd => wd.EventType);
            entity.HasIndex(wd => wd.NextRetryAt);
        });

        // Product entities: every IEntityTypeConfiguration<T> under App/ in this assembly. Before the organization
        // filter, which covers only entities the model already has.
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly,
            type => type.Namespace?.Contains(".App.") == true);

        ApplyOrganizationQueryFilters(builder);
    }

    private void ApplyOrganizationQueryFilters(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (!typeof(IOrganizationScoped).IsAssignableFrom(entityType.ClrType))
                continue;

            var method = typeof(ApplicationDbContext)
                .GetMethod(nameof(ApplyFilterToEntity),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .MakeGenericMethod(entityType.ClrType);

            method.Invoke(this, new object[] { builder });
        }
    }

    // Fails closed: without system scope, no visible organizations means no rows.
    private void ApplyFilterToEntity<T>(ModelBuilder builder) where T : class, IOrganizationScoped
    {
        builder.Entity<T>().HasQueryFilter(e =>
            IsSystemScope || VisibleOrganizationIds.Contains(e.OrganizationId));
    }
}
