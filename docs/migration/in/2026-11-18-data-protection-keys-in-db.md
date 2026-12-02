---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Server.Database.Core.ApplicationDbContext
  - Server.Database.Core.Data.AuditInterceptor
  - Server.Services.Core.Authentication.ConfigurationExtensions
  - Server.Api.Program
status: pending
related:
  - Tentrie #1315 Linux Support (feature/1315-linux-support)
  - Tentrie migration Postgres 20261118210327_AddDataProtectionKeys
---

# Persist the ASP.NET Core data-protection key ring in the database

## Why

ASP.NET Identity signs password-reset and email-confirmation tokens with data-protection keys
(antiforgery uses them too). The template never configures data protection, so the keys sit in
the default location, the user profile: `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys` on Windows,
`~/.aspnet/DataProtection-Keys` on Linux.

That works on a dev machine, IIS and Azure App Service. In a container the folder is inside the
container's own file system. Every redeploy creates a fresh key ring, and every reset or
confirmation link already emailed stops working. Two instances would also never share keys.
ASP.NET logs a startup warning about it, which is easy to miss.

Storing the keys in the application database fixes all three problems: they survive redeploys,
are shared across instances, and are covered by database backups. Any fork deploying to
containers needs this.

## Current state

| Surface | Pattern | Consequence |
| --- | --- | --- |
| `Server.Services.Core.Authentication.ConfigurationExtensions.AddAppIdentity` | Configures `DataProtectionTokenProviderOptions` only | Keys in the default, per-machine profile folder |
| `Server.Database.Core.ApplicationDbContext` | No key table | — |
| `Server.Database.Core.Data.AuditInterceptor` | Audits every tracked entity except `AuditLog` | A key table would be copied, private key XML included, into `AuditLogs` |

## Proposed change

1. `Database/Core/Core.csproj`: add `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore`
   (same version as the other `Microsoft.AspNetCore.*` packages, 10.0.14 in Tentrie). It
   carries no HTTP abstractions.
2. `ApplicationDbContext` implements `IDataProtectionKeyContext`:

```csharp
public DbSet<DataProtectionKey> DataProtectionKeys { get; set; }
```

3. `AuditInterceptor.CaptureAuditEntries`: skip the key rows, which hold private key material:

```csharp
if (entry.Entity is DataProtectionKey)
    continue;
```

4. `Server.Services.Core.Authentication.ConfigurationExtensions`: new method

```csharp
public static void AddAppDataProtection(this IServiceCollection services, string applicationName)
{
    services.AddDataProtection()
        .SetApplicationName(applicationName)
        .PersistKeysToDbContext<ApplicationDbContext>();
}
```

The application name matters: without it, keys are isolated by content-root path, which differs
between a dev machine and a container.

5. `Program.cs`, right after `AddAppIdentity()`:

```csharp
builder.Services.AddAppDataProtection(builder.Environment.ApplicationName);
```

`ApplicationName` is the Api assembly name, which is stable everywhere and already distinct per
fork.

6. Migration: one table, `DataProtectionKeys (Id int identity PK, FriendlyName text null, Xml text null)`.
   Each repo generates its own (`dotnet ef migrations add AddDataProtectionKeys --project
   src/Server/Database/Postgres --startup-project src/Server/Api`). Tentrie generated Postgres
   only; its SQL Server provider is deferred.

## Affected shared surface

- `Server.Database.Core.ApplicationDbContext`: interface and DbSet
- `Server.Database.Core.Data.AuditInterceptor`: one skip clause
- `Server.Services.Core.Authentication.ConfigurationExtensions`: new method
- `Server.Api.Program`: one line
- Provider migrations (per repo)

## Verification

- `dotnet build`, then `dotnet test`.
- Start the app on an empty `DataProtectionKeys` table. The log should show one
  `No XML encryptor configured. Key {…} may be persisted to storage in unencrypted form` warning,
  and the table should get one row. Restart: no new key warning, and the row count is
  unchanged.
- `AuditLogs` has no rows for `DataProtectionKeys`.

## Open questions

- Keys are stored unencrypted, so anyone who can read the database can forge reset tokens. That
  same person can already read every user row, so it adds no new exposure. Encrypting the key
  ring (`ProtectKeysWithCertificate`, or a KMS) can come later.
