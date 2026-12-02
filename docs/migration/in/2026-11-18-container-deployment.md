---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - Dockerfile, .dockerignore, .gitattributes (repo root)
  - deploy/ (compose, Caddyfile, postgres image, backup scripts, RUNBOOK.md, env templates)
status: pending
related:
  - Tentrie #1316 Containers and backups (feature/1315-linux-support)
  - 2026-11-18-hosted-publish-index-html.md (needed first: the app does not publish without it)
  - 2026-11-18-forwarded-headers-behind-proxy.md, 2026-11-18-data-protection-keys-in-db.md,
    2026-11-18-storage-path-and-s3-provider.md, 2026-11-18-skiasharp-linux-native-assets.md
---

# Container deployment kit: app image, Postgres + WAL-G, Caddy, backups

## Why

Every fork deploys the same host the same way: one Linux server, Docker Compose, Caddy for TLS,
Postgres with continuous WAL archiving to S3. These files have no product logic. Keeping them in
the template means a fix to a backup script or the Dockerfile reaches every product.

They aren't under a `Core/` namespace. Treat the whole `deploy/` folder plus the root
`Dockerfile`, `.dockerignore` and `.gitattributes` as shared surface. A fork changes only
values, never the files.

## Proposed change

Copy from Tentrie as-is, then replace the product name. Mark the scripts executable in git
(`git update-index --chmod=+x deploy/backup/*.sh deploy/postgres/archive-wal.sh`):

| File | What it is |
| --- | --- |
| `Dockerfile` | SDK stage on `$BUILDPLATFORM`, `dotnet publish -a $TARGETARCH`; `aspnet:10.0` runtime as `$APP_UID`, port 8080, `/health` HEALTHCHECK via bash `/dev/tcp`. Entry point is the Api assembly name |
| `.dockerignore` | bin/obj, secrets, local storage |
| `.gitattributes` | LF for `*.sh`, `Dockerfile`, `Caddyfile`, `deploy/**`. Without it a Windows checkout copies CRLF scripts into images |
| `.gitignore` | append `!deploy/backup/` — the stock Visual Studio rule `Backup*/` otherwise ignores the scripts folder silently. Also ignore `deploy/.env` and `deploy/.env.local` |
| `deploy/postgres/Dockerfile` + `archive-wal.sh` | `postgres:17-bookworm` + WAL-G v3.0.9 (`pg-22.04` build, sha256-pinned, libsodium built in) |
| `deploy/docker-compose.yml` | caddy, app, postgres; fixed subnet `172.30.0.0/24` = `ReverseProxy:KnownNetworks`; app gets an explicit env list (no Postgres superuser or WAL-G secrets) |
| `deploy/docker-compose.local.yml` + `.env.local.example` | local trial with SeaweedFS as S3 (MinIO stopped publishing images) |
| `deploy/Caddyfile` | `{$DOMAIN}` → `app:8080` |
| `deploy/.env.example` | every setting, with how to generate the secrets |
| `deploy/backup/*.sh` + `tentrie-backup.cron` | base backup, `pg_dump` via `wal-g st put`, WAL backlog check, PITR restore, dump restore, monthly drill |
| `deploy/RUNBOOK.md` | setup, deploy/rollback, backups, restores, drill log, rotation, troubleshooting |

**Names to replace per fork:**

- `tentrie` in `name:` (compose project), image names and default database/user
- bucket names in `.env.example`
- `DevInstance.Tentrie.Server.Api.dll` in the Dockerfile `ENTRYPOINT`
- the `/opt/tentrie` paths in the cron file and runbook
- the file name `tentrie-backup.cron`

## Decisions worth keeping

- **No `wal-g delete`.** The server role cannot delete from the backups bucket; S3 lifecycle
  rules expire old objects (30 days for `walg/`, 35 for `dumps/`). Nightly full backups make
  age-based expiry safe.
- **Build on linux/amd64.** DartSassBuilder ships its V8 native for linux-x64 only; cross-publish
  produces arm64.
- **Disaster recovery never starts an empty Postgres first.** A fresh cluster would archive its
  own WAL into the same prefix. `restore-pitr.sh` restores before Postgres ever starts.
- **`check-wal.sh` watches the `.ready` backlog,** not the age of the last archived segment, so an
  idle database doesn't raise false alarms.
- **Restores follow the base backup's timeline** (`recovery_target_timeline = 'current'` in
  `restore-pitr.sh` and `restore-drill.sh`). Postgres' default, `latest`, follows the newest
  timeline in the archive; after a restore has been undone that is the abandoned one, and every
  later restore fails with "requested timeline N is not a child of this server's history".
- **The SDK stage sets `DOTNET_ROLL_FORWARD=Major`.** DartSassBuilder 1.1.0 is a net8.0 tool;
  the SDK 10 image has only the .NET 10 runtime, and the build fails with exit code 150.
- **No ACME email in the Caddyfile.** `email {$ACME_EMAIL}` with the variable empty stops Caddy
  from starting, and Let's Encrypt no longer sends expiry emails.
- **`GSS Encryption Mode=Disable`** in the app's connection string: otherwise Npgsql logs a
  `libgssapi_krb5.so.2` error on every connection in the .NET image.
- **Local trial ports are 18000/18080/18443** (`LOCAL_*_PORT` in `.env.local`): Windows' HTTP.sys
  often holds 80 and 8080.

## Verification

Tentrie ran section 8 of RUNBOOK.md (local trial) on 2026-11-18 with Docker Desktop and WSL
Ubuntu 24.04 (amd64 images):

- both images build; the stack starts; migrations run; `/setup` creates the owner and the Desktop
  client signs in; `/` and `/mobile/` answer through Caddy;
- the storage contract tests (`TENTRIE_TEST_S3_SERVICEURL=http://s3:8333`) pass against SeaweedFS;
- `base-backup.sh`, `check-wal.sh`, `dump.sh` and `restore-drill.sh` pass;
- `restore-pitr.sh` to `latest` and to a set time (before the owner existed: 0 users) work;
  undoing a restore by putting `pgdata.before-restore-*` back, then restoring again, works.

Not covered: the arm64 image on Graviton, real S3 with an instance role, Let's Encrypt, Object
Lock. Those come with the first EC2 deploy.

## Open questions

- S3 Object Lock and WAL-G uploads: Object-Lock buckets require Content-MD5 or a checksum header
  on PUT, and it hasn't been verified that WAL-G sends one. RUNBOOK.md says to test it before
  relying on it.
