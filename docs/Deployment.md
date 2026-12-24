# Deployment models and support

How to host a DevCoreApp-based product, what each model gives you, and how to run it afterwards.

The files: [`Dockerfile`](../Dockerfile), [`deploy/`](../deploy/RUNBOOK.md) and
[`azure-pipelines-release.yml`](../azure-pipelines-release.yml) for Linux, [`deploy-iis/`](../deploy-iis/README.md) for Windows.
A new product replaces the name first: see [Start a product](#start-a-product).

## Choose a model

| Model | Use it for | Support | Used by |
|---|---|---|---|
| [A. Linux, Docker Compose](#model-a-linux-with-docker-compose) | New production deployments | **Recommended** | Tentrie |
| [B. Windows, IIS](#model-b-windows-with-iis) | Products already on IIS | **Maintained** | ThreadIQ, NoCrast |
| [C. Local container trial](#model-c-local-container-trial) | Testing a release, backups and restores | **Supported**, not for real data | Tentrie |
| [D. Development](#model-d-development) | Writing code | **Supported** | All |
| [Other hosts](#other-hosts) | Azure App Service, ECS, Kubernetes, several instances | **Not supported** | None |

- **Recommended:** new work and improvements go here.
- **Maintained:** fixes only. Plan a move to A when the server needs replacing.
- **Not supported:** no scripts and no testing.

| | A. Linux | B. IIS |
|---|---|---|
| Release starts with | `v*` git tag | `v*` git tag |
| Server access for deploys | AWS SSM, no open admin port | WinRM over HTTPS, port 5986, with a password |
| Data lost if the disk dies | About 1 minute | Up to a day |
| Restore to a chosen moment | Yes, last ~29 days | No, only to a nightly dump |
| Backup before each deploy | Yes | Yes |
| Health check after deploy | Yes, container and public URL | Yes, public URL |
| Rollback | Redeploy the previous image | Rebuild and redeploy an older version |
| Uploaded files | S3, versioned | Server disk |
| Server setup | Terraform and a runbook | By hand |
| Rough AWS cost | $35–40 a month (Tentrie's estimate) | Not documented |

## Start a product

1. Replace `devcoreapp` with the product's short name and `DevCoreApp` with its name in `Dockerfile`, `deploy/`, `deploy-iis/`,
   `azure-pipelines-release.yml` and `docs/ReleasePipeline.md`, and rename `deploy/backup/devcoreapp-backup.cron`.
2. Keep the model you use and delete the other: `deploy-iis/` for a Linux product, or `Dockerfile`, `deploy/` and
   `azure-pipelines-release.yml` for a Windows one. Both pipelines react to the same `v*` tags.
3. For Linux, run the [local trial](#model-c-local-container-trial) once before creating a server.

## What every model shares

### One application, one database

`dotnet publish src/Server/Api/DevCoreApp.Server.Api.csproj -c Release` produces everything: the API, the Desktop client at `/`,
the Mobile client at `/mobile`, SignalR and the background worker. Clients need no separate deployment.

On start the app applies pending migrations and runs the seeders. So:

- the database user must own the tables;
- a failed migration stops the app from starting;
- **a migration must still work with the previous release.** Add a column in one release and remove the old one in the next.
  Otherwise a rollback also needs a database restore.

### Run exactly one instance

SignalR has no backplane, settings and feature flags are cached in memory, and migrations run at startup. Two instances would
miss each other's notifications and cache changes. Scale up, not out.

### Database

Use **PostgreSQL**. Every deployment runs on it, and the backup, restore and monitoring steps in this guide are written for it.

**SQL Server is still supported, but not actively developed** until there is a live SQL Server client. The provider stays
in the code, but its migrations are paused and incomplete, so **the app does not run on it today**. There are no deployment
or backup scripts either. Before a first SQL Server deployment:

1. Bring the provider up to date, as described in
   [SQL Server status](../src/Server/Database/ReadMe.md#sql-server-status). Then apply its migrations to an empty database,
   start the app and test it fully.
2. Decide what replaces the Postgres-only parts: the audit triggers and the `ApplicationLogs` sink.
3. Set up and rehearse backup and restore.

### Settings to provide

Pass them as environment variables (`Section__Key`). Never commit real values.

| Setting | Needed | Notes |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT=Production` | Always | |
| `Database__Provider` | Always | `Postgres`. `SqlServer` is supported but not actively developed; see [Database](#database) |
| `ConnectionStrings__PostgresConnection` | Always | Or `SqlServerConnection` |
| `JwtSettings__Secret` | Always | At least 64 random characters. Changing it signs everyone out |
| `App__BaseUrl` | Always in production | Public address, used in links that background jobs send |
| `ReverseProxy__KnownNetworks__0` | Behind a proxy | The proxy's network. Without it, redirects loop and logs show the proxy's IP |
| `EmailConfiguration__*` | For email | `Provider` is `MailKit` or `Ses`; see [AmazonSes.md](AmazonSes.md) |
| `StorageConfiguration__BasePath` | Always | **Set an absolute path outside `wwwroot`** and outside the app folder, or a deploy can remove the files. Not used with `Provider` = `S3` |
| `DataProtection__ApplicationName` | Rarely | Only for a product that already has protected data under another name. Changing it makes that data unreadable |
| `HealthEndpoints__ReadySharedSecret` | For monitoring | Sent as the `X-Health-Key` header |
| `Notifications__RealTime` | Optional | `false` if the host cannot hold WebSocket connections |

### Data to keep and back up

| What | If you lose it |
|---|---|
| Database | Everything |
| Uploaded files | Attachments, unless they are in S3 |
| Data-protection keys | They are in the database (`DataProtectionKeys`). Without them password-reset links stop working, and credentials that a product encrypts with them become unreadable |
| Secrets and the backup encryption key | Users sign in again. **Encrypted backups cannot be opened** |

Keep secrets in a password manager as well as on the server.

### First start

1. Open `https://<domain>/setup` and create the owner. The page disappears once a user exists, so do it right away.
2. Check `https://<domain>/health`: it must answer 200.
3. Check `/health/ready` with the `X-Health-Key` header. It covers the database, the background worker and stuck email.
4. Send a password-reset email and confirm that it arrives.

## Model A: Linux with Docker Compose

```
Internet ──443──► Caddy (TLS) ──8080──► App ──► Postgres 17 + WAL-G ──► S3 backups
                                         └────────────────────────────► S3 files
```

One EC2 server runs three containers. Only Caddy accepts traffic from the internet. S3 and image access come from the server's
IAM role, so no AWS keys are stored on it.

| Part | Setup |
|---|---|
| Server | `t4g.medium` (ARM), Ubuntu 24.04, 40 GB encrypted disk, daily disk snapshot kept 7 days |
| Network | Ports 80 and 443 only. No SSH; shell access is through AWS Session Manager |
| Certificates | Caddy gets and renews them from Let's Encrypt |
| Images | Amazon ECR. A tag can be pushed only once |
| Infrastructure | Terraform in `deploy/terraform`, state in S3 |

### Set up a server

Details: [Terraform](../deploy/terraform/README.md), [runbook](../deploy/RUNBOOK.md), [release pipeline](ReleasePipeline.md).

1. In `deploy/terraform`, fill in `backend.hcl` and `terraform.tfvars`, then run `terraform init`, `plan` and `apply`.
2. Add the DNS records from `terraform output dns_records`. Request SES production access early; it can take a day.
3. Build and push the app and Postgres images. **Build on x64 Linux:** the SCSS compiler does not run on ARM, and the
   Dockerfile cross-compiles for the ARM server.
4. Copy the `deploy/` folder to `/opt/<product>`. Create `.env` from `.env.example`, set mode 600, and generate each secret with
   `openssl rand -hex 32`.
5. Run `docker compose up -d`, then follow [First start](#first-start).
6. Install the backup schedule and run `backup/base-backup.sh` once. **There is no restore point until it finishes.**
7. Create the three healthchecks.io checks and put their addresses in `.env`.
8. Run `backup/restore-drill.sh` before any real data goes in.

### Release

```bash
git tag v1.2.0 && git push origin v1.2.0
```

The pipeline builds the image, uploads the matching `deploy/` files, and runs `deploy.sh` on the server. The script pulls the
image, dumps the database, switches the version and waits until the app is healthy. The pipeline then checks the public URL.

### Roll back

Run the pipeline on the previous tag, or run `sudo /opt/<product>/deploy.sh v1.1.0` on the server. Nothing rolls back by itself.
If the new release ran a migration the old code cannot use, restore the database first.

### Backups

| Backup | When | Kept |
|---|---|---|
| Transaction log (WAL) | Continuously, within 60 seconds | 30 days |
| Full backup | 02:00 UTC | 30 days |
| Database dump | 03:00 UTC and before each deploy | 35 days |
| Uploaded files | On upload, S3 versions | Old versions 30 days |

Backups are encrypted, and the server's role cannot delete them.

| Need | Command |
|---|---|
| Go back to a moment | `backup/restore-pitr.sh --yes "2026-12-03 14:32:00+00"` |
| Recover the latest state | `backup/restore-pitr.sh --yes latest` |
| Get one table back | `backup/restore-dump.sh <dump>` restores into a separate database |

**If the whole server is lost, restore before starting Postgres.** An empty Postgres would write its own log over the real
backup history. The runbook has the steps.

### Limits

- One server in one zone. Replacing it means downtime.
- S3 Object Lock is off, because it has not been tested with WAL-G.
- The images are ARM. An x64 server needs a different build platform.

## Model B: Windows with IIS

The app runs inside IIS on a Windows server. Postgres runs on the same machine. Server setup, pipeline variables and rollback
commands are in [`deploy-iis/README.md`](../deploy-iis/README.md).

Two settings matter most:

- **Keep the pool running:** Start Mode `AlwaysRunning`, Idle Time-out `0`, Preload Enabled `true`. Background jobs run inside
  the app. If IIS puts it to sleep, email, webhooks and sync wait for the next visitor.
- **Keep uploads outside the site folder.** Each deploy empties it. The script refuses a storage path inside it.

The app user must own the database tables, or startup fails with `42501: must be owner of table`.

### Release

Push a `v*` tag. The pipeline publishes the app and sends the package over WinRM. The script dumps the database, stops the site,
replaces the files, writes the settings into `appsettings.json`, starts the site and waits for the health check. Users see
downtime while this runs. A failed upload or dump stops the deploy before the site is touched.

### Roll back

Run the pipeline on the previous tag. If a migration ran, restore the dump from just before the deploy first. Everything entered
since that dump is lost.

### Known weaknesses

- The scripts do not verify the server's WinRM certificate when they send the administrator password. Restrict port 5986 to the
  agent, or install a trusted certificate and remove the skip options.
- Restores have no script and no drill. Practise one on another machine.
- The scripts were merged from ThreadIQ and NoCrast and tested piece by piece, but this version has **not yet deployed to a real
  server**. Try it on a test site first.
- ThreadIQ and NoCrast still run their own older scripts, without the dump and the health check. NoCrast's backup calls
  PostgreSQL 14, which stopped getting updates in November 2026.

## Model C: Local container trial

The model A stack on your own machine, with SeaweedFS standing in for S3. It needs Docker on x64, but no AWS account or domain.

```bash
cd deploy
cp .env.local.example .env.local
docker compose -f docker-compose.yml -f docker-compose.local.yml --env-file .env.local up -d --build
```

Open `http://localhost:18000`. Use it to check a Dockerfile change, a migration, or the backup and restore scripts before a
release. Add `down -v` to the same `docker compose` command to delete everything. If the trial of another product runs on the
same machine, change the ports and `COMPOSE_SUBNET` in `.env.local`.

## Model D: Development

```bash
dotnet run --project src/Server/Api/DevCoreApp.Server.Api.csproj                   # needs Postgres
dotnet run -c ServiceMocks --project src/Server/Api/DevCoreApp.Server.Api.csproj   # in-memory mocks
```

More options are in the root `CLAUDE.md`, under "Build, Test, and Run Commands".

## Other hosts

| Host | What it would need |
|---|---|
| Azure App Service | A new pipeline Always On, WebSockets, and storage outside the app folder |
| ECS or another container service | The model A image, an external database with its own backups, S3 storage, and one task at most, including during deploys |
| Kubernetes | The same, plus a `Recreate` update strategy |
| Several instances | A SignalR backplane, a shared cache, migrations as a separate step, and keys in the database |
| Managed Postgres (RDS) | Works by changing the connection string. It replaces the WAL-G scripts |

## Support and operations

### What to watch

| Signal | Means | First step |
|---|---|---|
| `/health` fails | App or proxy is down | A: `docker compose ps`, then `logs app`. B: application pool state, Windows Event Log |
| `/health/ready` fails | Database, worker or email problem | Read the JSON: it names the failing check |
| WAL check stops (A) | Backups are falling behind | `docker compose logs postgres`, free disk, S3 access |
| Dump missing (B) | No backup last night | Task Scheduler history, free disk |
| Certificate has under 14 days left | Renewal is failing | A: `logs caddy`, DNS. B: the renewal task |
| Disk over 80 % | Postgres will stop when it is full | Old images, logs, old dumps |

Point an external monitor at `/health`. The server cannot report its own outage.

Every error response carries a correlation id. Search for it in `ApplicationLogs`, or in the container log if the database is down.

### Common problems

| Problem | Likely cause |
|---|---|
| App restarts in a loop | Missing setting or failed migration. The last log lines say which |
| Redirect loop, or links start with `http://` | `ReverseProxy__KnownNetworks` or `App__BaseUrl` is missing |
| No email arrives | Open `/admin/email-log`. No entry: the request failed. Stuck as queued: the worker is not running or the task was not saved (D1). Failed: the entry has the reason |
| Everyone was signed out | The JWT secret changed |
| Reset links fail after a deploy | Data-protection keys were not kept |
| `ApplicationLogs` is empty | The table does not exist, or, in a fork without the UTC fix (D5), the server is not on UTC |
| Files missing after a deploy (B) | Uploads were inside the site folder |
| No live notifications | WebSockets are blocked. The feature works again after enabling them, or set `Notifications__RealTime` to `false` |

### Regular work

| How often | A. Linux | B. IIS |
|---|---|---|
| Daily | Alerts only | Check that the dump was copied off the server |
| Monthly | Run the restore drill and record it | Restore a dump on another machine; install Windows updates |
| Monthly | `dotnet list package --vulnerable`, rebuild, release | The same |
| Quarterly | Reboot for kernel updates; review IAM access and budget | Review administrator and WinRM access |
| Yearly | Rotate secrets; check Postgres and .NET support dates | The same |

Ubuntu security updates install themselves in model A. Container images do not: they update only when you rebuild them.

### Rotate a secret

- **Database password:** change it in Postgres, then in the settings, and restart the app.
- **JWT secret:** change the setting and restart. Everyone signs in again.
- **Backup key (A):** old backups still need the old key. Keep it for 35 days and take a new full backup right away.

### Who does what

Fill this in for each product.

| Role | Responsible for | Name |
|---|---|---|
| Release owner | Tags releases, checks health, decides on rollback | |
| Server owner | Updates, access, backups, restore drill | |
| First contact for outages | Receives the alerts | |
| Holder of secrets | Password manager, backup key | |

## Move from IIS to Linux

1. Bring in reverse proxy support, SkiaSharp for Linux, safe storage paths and S3 (tasks T3 to T5, or N3 and N5).
2. **Import the existing data-protection keys** and keep the same application name. Check that stored credentials still decrypt.
3. Set up model A and rehearse with a copy of the database.
4. Lower the DNS time-to-live a day ahead.
5. Stop the IIS site. Dump the database, restore it on the new server, and copy uploads to S3 under the same paths.
6. Reuse the JWT secret, so nobody has to sign in again.
7. Start the app, check it, take a full backup, then switch DNS.
8. Keep the old server stopped but intact for two weeks.

To go back, point DNS at the old server. Anything entered on the new one since the switch is lost.

## What has been tested

| What | Result |
|---|---|
| Model A on a local machine (x64), 2026-12-24 | Passed: start, setup, upload to S3, base backup, dump, restore drill, point-in-time restore |
| Model A on AWS from DevCoreApp | Not done. Tentrie runs the same files in production |
| Terraform | `validate` passes. Not applied from DevCoreApp |
| Model B scripts | Dump, settings and safety checks tested on Windows PowerShell 5.1. No deployment to a server |
| Real Amazon SES and S3 | Not tested. S3 was tested against SeaweedFS |
