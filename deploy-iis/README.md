# IIS deployment kit

Deploys the app to IIS on a Windows server from an Azure DevOps agent, over WinRM. When to choose this model, and how it
compares with the Linux stack in [`../deploy`](../deploy/RUNBOOK.md): [`docs/Deployment.md`](../docs/Deployment.md).

| File | Runs on | What it does |
|---|---|---|
| `azure-pipelines-release.yml` | Agent | On a `v*` tag: publish, compress, deploy |
| `deploy-to-iis.ps1` | Agent | Upload, database dump, stop, replace files, write settings, start, health check |
| `backup-db.ps1` | Server | One `pg_dump`. Used before each deploy and by the nightly task |
| `copy-db-back.ps1`, `azure-pipelines-dbbackup.yml` | Agent | Every day: move the dumps off the server, verified by SHA256 |

The scripts need Windows PowerShell 5.1 on both sides.

## Set up the server once

1. Install the **.NET 10 Hosting Bundle**, IIS with WebSockets, and PostgreSQL.
2. Create the app pool: No Managed Code, Start Mode `AlwaysRunning`, Idle Time-out `0`, no scheduled recycling. Background
   jobs run inside the site and stop with it.
3. Create the site with an HTTPS binding and Preload Enabled `true`.
4. Create the database and a user that **owns** it. The app applies migrations at startup, and only an owner can change tables.
5. Enable WinRM over HTTPS (port 5986) and allow it only from the agent. The scripts do not verify the server's
   certificate, because it is normally self-signed.
6. Copy `backup-db.ps1` to `C:\scripts` and schedule it daily at 05:00 UTC. Run it as an account whose `pgpass.conf` holds the
   database password:

   ```powershell
   powershell -File C:\scripts\backup-db.ps1 -DbName <db> -DbUser <user>
   ```

## Set up Azure DevOps once

Create the variable group **`devcoreapp-iis`** (rename it per product in both YAML files):

| Variable | Example | Secret |
|---|---|---|
| `AppName` | IIS site and app pool name | |
| `DestinationPath` | `C:\inetpub\devcoreapp`. **Replaced on every deploy** | |
| `StoragePath` | `C:\devcoreapp-files`. Must be outside `DestinationPath` | |
| `BaseUrl` | `https://app.example.com` | |
| `ServerName`, `ServerUser` | | |
| `ServerPassword` | | Yes |
| `DbName`, `DbUser`, `DbPort` | | |
| `DbPassword` | | Yes |
| `JwtSecret` | At least 32 random characters | Yes |
| `HealthSecret` | Value of the `X-Health-Key` header | Yes |
| `EmailProvider`, `AwsRegion`, `EmailFrom` | `Ses`, `us-east-1`, `noreply@example.com` | |

For SMTP set `EmailProvider` to `MailKit` and add `-SmtpServer`, `-SmtpPort`, `-SmtpUser` and `-SmtpPassword` to the pipeline.
A password that contains `'` breaks the argument quoting.

Then create one pipeline from `azure-pipelines-release.yml` and one from `azure-pipelines-dbbackup.yml`. Do not also create
the Linux release pipeline: both react to the same tags.

The very first deploy has no database content to dump. If the database does not exist yet, add `-SkipBackup` for that run.

## Settings

`deploy-to-iis.ps1` writes the values into the deployed `appsettings.json`. Comments are lost there; the file in the
repository is unchanged. Data-protection keys are in the database, so there is no key folder to keep. A product that moves
from a key folder must import its keys first and set `DataProtection:ApplicationName` to the old name.

## Rollback

1. Run the release pipeline on the previous tag.
2. If the failed release applied a migration the old version cannot work with, stop the site first and restore the dump from
   just before the deploy:

   ```powershell
   pg_restore --clean --if-exists -U <user> -d <db> C:\_db-back\backup-<db>-<time>-predeploy.dump
   ```

Everything written since that dump is lost.
