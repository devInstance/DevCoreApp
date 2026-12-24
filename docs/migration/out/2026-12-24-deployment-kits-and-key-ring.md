---
origin: DevCoreApp
targets: [Tentrie, ThreadIQ, NoCrast]
scope:
  - Server.Database.Core.ApplicationDbContext, Server.Database.Core.Data.AuditInterceptor
  - Server.Services.Core.Authentication.ConfigurationExtensions (AddAppDataProtection)
  - Server.StorageProcessor.Core.IFileStorageProvider (Name), Server.Services.Core.Files.FileService
  - Dockerfile, .dockerignore, .gitattributes, deploy/, azure-pipelines-release.yml, docs/ReleasePipeline.md
  - deploy-iis/ (new)
  - docs/Deployment.md
status: pending
related:
  - "#1396: Re-sync wth product project dec 2026"
  - docs/CoreSyncTasks.md — D6 to D10; fork tasks T4, T5, N3
---

# Data-protection keys in the database, shared Linux and IIS deployment kits

## Why

The deployment files existed only in the forks and had drifted apart. DevCoreApp now holds one copy of each.

## What each fork needs

| Change | Tentrie | ThreadIQ | NoCrast |
|---|---|---|---|
| 1. Key ring in the database | Has it | Yes, **import the old keys first** | Yes |
| 2. Storage provider name | Yes | With the storage change of `core-fixes-phase-1` | No file storage |
| 3. Linux kit | Take the differences below | When it moves to Linux | When it moves to Linux |
| 4. IIS kit | No | Replaces `ec2/` | Replaces `ec2/` |

## Proposed change

1. **Key ring.** As in Tentrie's `2026-11-18-data-protection-keys-in-db`, plus `DataProtection:ApplicationName` for a product
   that already has protected data. Generate one migration, `AddDataProtectionKeys`. ThreadIQ encrypts mailbox and AI
   credentials with its keys: copy each key file's XML into `DataProtectionKeys` and set the old application name before the
   first start, or those credentials are lost.
2. **Storage provider name.** `IFileStorageProvider.Name` replaces the hard-coded `"Local"` in `FileService`. Records that Tentrie
   wrote while on S3 say `Local`. Correct them with an update if the value is ever used.
3. **Linux kit.** Differences from Tentrie's files:
   - email goes through SES by default (`EMAIL_PROVIDER`, `EMAIL_FROM`, `EMAIL_FROM_NAME`; the `SMTP_FROM_*` names are gone);
   - `COMPOSE_SUBNET` makes the network configurable, so two products can run their trial on one machine;
   - the backup scripts read `APP_DIR`, `APP_ENV_FILE` and `APP_COMPOSE_ARGS` instead of `TENTRIE_*`;
   - `.gitignore` covers saved Terraform plans.
4. **IIS kit.** `deploy-iis/` merges both `ec2/` folders. New: a database dump before each deploy, a health check after it, a
   refusal to run with a short JWT secret or with uploads inside the site folder, and no product values in the scripts.

## Verification

- Request a password reset, restart the app, then use the link: it works. `AuditLogs` has no `DataProtectionKeys` rows.
- Linux: run the local trial in `deploy/RUNBOOK.md` section 8, including the restore drill.
- IIS: deploy to a test site first. The merged script has not run against a real server yet.
