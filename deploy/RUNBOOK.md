# DevCoreApp — Operations Runbook

How to set up, deploy, back up and restore the DevCoreApp production stack on one Linux server
(EC2, Docker Compose). How this compares with the other models:
[`docs/Deployment.md`](../docs/Deployment.md).

| Container | Image | Role |
| --- | --- | --- |
| `caddy` | `caddy:2` | TLS (Let's Encrypt) on 80/443, reverse proxy to `app:8080` |
| `app` | `devcoreapp/app:<version tag>` (ECR) | API, both WASM clients, SignalR, background jobs; runs migrations on start |
| `postgres` | `devcoreapp/postgres-walg:17-3.0.9` (ECR) | Postgres 17 + WAL-G; archives WAL to S3; not reachable from outside |

```
/opt/devcoreapp/                 = the repo's deploy/ folder, plus .env
├── docker-compose.yml
├── Caddyfile
├── deploy.sh                 one release: pull, pre-deploy dump, TAG, up, health wait
├── .env                      secrets, mode 600, root-owned (template: .env.example)
└── backup/                   lib.sh, base-backup.sh, dump.sh, check-wal.sh,
                              restore-pitr.sh, restore-dump.sh, restore-drill.sh,
                              devcoreapp-backup.cron
```

All commands below run on the server as root from `/opt/devcoreapp` unless stated otherwise.

**Getting a shell.** There is no SSH (no port 22, no key pair). Connect with Session Manager from
a machine with the AWS CLI, the Session Manager plugin and the `devcoreapp` profile
([`terraform/README.md`](terraform/README.md)):

```bash
aws ssm start-session --profile devcoreapp --region us-east-1 --target <instance_id>
sudo -i && cd /opt/devcoreapp
```

`terraform output ssm_command` prints the exact command.

## 1. Building the images

From a checkout, on a **linux/amd64** builder with Docker Buildx (Desktop's SCSS compiler has no
arm64 native; the app is cross-published for arm64 anyway). Docker Desktop on Windows works,
from PowerShell or WSL; it emulates arm64 for the image's one `RUN` step.

```bash
# App — tag with the commit
docker buildx build --platform linux/arm64 -t "$ECR/devcoreapp/app:$(git rev-parse --short HEAD)" --push .

# Postgres + WAL-G — only when the Postgres or WAL-G version changes
docker buildx build --platform linux/arm64 -t "$ECR/devcoreapp/postgres-walg:17-3.0.9" --push deploy/postgres
```

`$ECR` = `terraform output -raw ecr_registry` (`<account>.dkr.ecr.us-east-1.amazonaws.com`); log in
first with `aws ecr get-login-password --profile devcoreapp --region us-east-1 | docker login --username AWS --password-stdin $ECR`.
With Docker Desktop that login fails with "error storing credentials … The stub received bad data"
(the ECR token is too long for the Windows credential store). Use a file-based config for the
login and the push: `export DOCKER_CONFIG=~/.docker-ecr` (WSL; containing `{}`) before both.
Tags are **immutable** in ECR: a commit is pushed once, and a rebuild of the same commit is
rejected (build from a new commit instead). **Releases are built by the pipeline**
(`azure-pipelines-release.yml`, tagged with the `v*` git tag; [`docs/ReleasePipeline.md`](../docs/ReleasePipeline.md));
build by hand only for a trial or when the pipeline is unavailable.

## 2. First-time server setup

Terraform ([`terraform/README.md`](terraform/README.md)) creates the server and everything it
needs: instance role, buckets, ECR repositories, Elastic IP, security group (80/443 only),
**IMDSv2 with hop limit 2** (containers reach the instance metadata service through one extra
network hop; with the default of 1 the SDKs inside them find no credentials). Its first-boot
script installs Docker Engine with the compose plugin, the ECR credential helper (root pulls
from ECR with no `docker login`), the AWS CLI and unattended security upgrades, and creates
`/opt/devcoreapp`. Check it finished: `tail /var/log/devcoreapp-user-data.log` ends with
"user-data finished". The DNS A record must point at the Elastic IP before Caddy can get a
certificate.

**Files reach the server through S3** (the backups bucket's `deploy/` prefix, which never
expires). On your machine, from the repository root:

```bash
SHA=$(git rev-parse --short HEAD)
BUCKET=$(terraform -chdir=deploy/terraform output -raw backups_bucket)
git archive --format=tar.gz -o "devcoreapp-deploy-$SHA.tgz" HEAD:deploy   # committed files only: no .env
aws s3 cp "devcoreapp-deploy-$SHA.tgz" "s3://$BUCKET/deploy/" --profile devcoreapp
```

On the server:

```bash
cd /opt/devcoreapp
aws s3 cp "s3://<backups bucket>/deploy/devcoreapp-deploy-<sha>.tgz" /tmp/
tar -xzf /tmp/devcoreapp-deploy-<sha>.tgz -C /opt/devcoreapp                 # leaves .env alone
cp .env.example .env && chmod 600 .env && nano .env
#   paste `terraform output -raw env_values`, generate every change-me (openssl rand -hex 32),
#   set TAG to the pushed app image's commit; mail goes through SES unless EMAIL_PROVIDER=MailKit
chmod +x backup/*.sh

docker compose up -d
docker compose logs -f app        # wait for "Now listening on: http://[::]:8080"
```

The same two steps update the compose file, Caddyfile or scripts later; `docker compose up -d`
applies them.

Then open `https://<DOMAIN>/setup` to create the owner account (it 404s once a user exists).

Install the backup jobs and take the first base backup at once (until one exists, archived WAL
has nothing to replay onto):

```bash
cp backup/devcoreapp-backup.cron /etc/cron.d/devcoreapp-backup && chmod 644 /etc/cron.d/devcoreapp-backup
backup/base-backup.sh
backup/check-wal.sh
```

Create three checks on healthchecks.io and put their ping URLs in `.env`:

| Check | `.env` key | Period / grace |
| --- | --- | --- |
| WAL archiving | `HC_WAL_URL` | 5 min / 15 min |
| Base backup | `HC_BASE_BACKUP_URL` | 1 day / 2 h |
| Logical dump | `HC_DUMP_URL` | 1 day / 2 h |

## 3. Deploy and rollback

**Normally: push a `v*` tag** (`git tag v0.1.1 && git push origin v0.1.1`). The release pipeline
builds the image, uploads that tag's deploy bundle, unpacks it into `/opt/devcoreapp` over SSM and
runs `deploy.sh` — see [`docs/ReleasePipeline.md`](../docs/ReleasePipeline.md). By hand, on the
server (the image must already be in ECR):

```bash
cd /opt/devcoreapp
sudo ./deploy.sh v0.1.1          # pull → pre-deploy dump → TAG in .env → compose up → wait healthy
curl -fsS https://<DOMAIN>/health                       # 200
curl -fsS -H "X-Health-Key: <HEALTH_READY_SECRET>" https://<DOMAIN>/health/ready
```

The app applies pending migrations on start. **Rollback** = rerun the pipeline on the previous
tag (the build is skipped, the image exists), or `sudo ./deploy.sh <previous tag>`.
If the bad release ran a migration the old code cannot read, restore the database to just
before the deploy (section 5) and then start the old tag. Keep migrations backward compatible
for one release so this is rarely needed.

## 4. Backups

| What | Where | When | How long |
| --- | --- | --- | --- |
| WAL segments | `WALG_S3_PREFIX` (`…-backups/walg`) | continuously, ≤ 60 s after a write | lifecycle: 30 days |
| Base backup | same | 02:00 UTC (`base-backup.sh`) | lifecycle: 30 days |
| Logical dump | `DUMPS_S3_PREFIX` (`…-backups/dumps`) | 03:00 UTC (`dump.sh`), and before each deploy | lifecycle: 35 days |
| Uploaded files | `FILES_BUCKET` (versioned) | on upload | old versions 30 days |
| Data-protection keys | Postgres table `DataProtectionKeys` | with the database | with the database |
| `.env` secrets | password manager | on change | forever |

Everything WAL-G writes is encrypted with `WALG_LIBSODIUM_KEY` and compressed (dumps are
already compressed by `pg_dump -Fc`). **Losing that key makes every backup unreadable.**

The server cannot delete backups: the instance role has no `s3:DeleteObject` on the backups
bucket, so `wal-g delete` is never used. S3 lifecycle rules expire old objects. With a nightly
full backup and a 30-day expiry, the restorable window is about the last 29 days.

**Backups bucket setup** (Terraform does this): versioning on; lifecycle rules
`walg/` expire current versions after 30 days, `dumps/` after 35 days, and permanently delete
noncurrent versions 1 day after they become noncurrent.
Object Lock (compliance, 14 days) additionally protects against an AWS-account compromise —
**test it with a real `base-backup.sh` before relying on it**: S3 requires a Content-MD5 or
checksum header on uploads to Object-Lock buckets, and whether WAL-G sends one has not been
verified. If uploads fail with "Content-MD5 OR x-amz-checksum- HTTP header is required", leave
Object Lock off; versioning plus a role without delete rights still stops the server from
destroying its own backups.

Logs of the jobs: `/var/log/devcoreapp-backup.log`. Postgres archive errors: `docker compose logs postgres`.

## 5. Restores

**Before any restore**, write down what happened and the target time (UTC, with offset).

### Point in time (the live database)

```bash
sudo backup/restore-pitr.sh --list                              # base backups and their times
sudo backup/restore-pitr.sh --yes "2026-12-03 14:32:00+00"     # uses LATEST base backup
sudo backup/restore-pitr.sh --yes "2026-12-01 09:00:00+00" base_00000001000000000000002A
sudo backup/restore-pitr.sh --yes latest                       # everything archived (lost disk)
```

The base backup must have **finished before** the target time — pick one from `--list` when going
back past the latest. The script stops the app, keeps the old data directory as
`pgdata.before-restore-<stamp>`, replays WAL to the target, promotes, starts the app and takes a
fresh base backup. Delete the old copy once satisfied (the script prints the command).

A restore to an earlier time starts a **new timeline**: from then on, `latest` means the latest
point of the restored history, not of the one you left. Rerunning with `latest` does not undo it.
To undo, put the kept copy back:

```bash
sudo docker compose stop app postgres
sudo docker compose run --rm --no-deps -u postgres --entrypoint bash postgres -c \
  'cd /var/lib/postgresql/data && mv pgdata pgdata.undone-$(date -u +%Y%m%dT%H%M%SZ) && mv pgdata.before-restore-<stamp> pgdata'
sudo docker compose up -d && sudo backup/base-backup.sh
```

If Postgres stops during recovery with "recovery ended before configured recovery target was
reached", the target is later than the archived WAL: rerun with an earlier time or `latest`.

### One table or a comparison (from a dump)

```bash
sudo backup/restore-dump.sh --list
sudo backup/restore-dump.sh 20261203T030000Z-nightly.dump      # → new database restore_<stamp>
sudo docker compose exec -u postgres postgres psql -d restore_<stamp>
# … copy rows back with INSERT … SELECT via dblink, or pg_dump -t one table and pg_restore it …
sudo docker compose exec -u postgres postgres dropdb restore_<stamp>
```

### Whole server lost

1. New instance from section 2, same `.env` (from the password manager), same buckets —
   but **do not run `docker compose up` yet**. A fresh Postgres would initialise an empty
   cluster and start archiving its own WAL into the same `WALG_S3_PREFIX`, overwriting the
   segment names of the real history.
2. `backup/restore-pitr.sh --yes latest` — it creates the volume, fetches the latest base
   backup and replays all archived WAL before Postgres ever starts empty.
3. `docker compose up -d`. Uploaded files are in S3 already; DNS moves with the Elastic IP.

## 6. Monthly restore drill

```bash
sudo backup/restore-drill.sh
```

Restores the latest backup plus all WAL into a throwaway container and compares row counts with
the live database. Record the result:

| Date | Restore time | Result | By |
| --- | --- | --- | --- |
| | | | |

## 7. Secrets rotation

| Secret | How |
| --- | --- |
| `POSTGRES_PASSWORD` | `docker compose exec -u postgres postgres psql -c "alter user devcoreapp password '<new>'"`, update `.env`, `docker compose up -d app` |
| `JWT_SECRET` | update `.env`, `docker compose up -d app` — every user signs in again |
| `HEALTH_READY_SECRET`, SMTP | update `.env`, `docker compose up -d app` |
| `WALG_LIBSODIUM_KEY` | do **not** change in place: old backups need the old key. Keep the old key until its backups have expired (30 days); take a new base backup right after changing it |

## 8. Local trial (no AWS)

On a machine with Docker (x64):

```bash
cd deploy
cp .env.local.example .env.local
docker compose -f docker-compose.yml -f docker-compose.local.yml --env-file .env.local up -d --build
# app: http://localhost:18000   (Caddy: https://localhost:18443 with its own CA; ports in .env.local)

export APP_COMPOSE_ARGS="-f docker-compose.local.yml" APP_ENV_FILE=.env.local
backup/base-backup.sh && backup/check-wal.sh && backup/dump.sh
backup/restore-drill.sh
backup/restore-pitr.sh --yes latest
```

SeaweedFS stands in for S3 (MinIO no longer publishes images). Tear down with
`docker compose -f docker-compose.yml -f docker-compose.local.yml --env-file .env.local down -v`.

## 9. Troubleshooting

| Symptom | Look at |
| --- | --- |
| Site down, Caddy up | `docker compose ps`, `docker compose logs --tail 200 app` |
| App restarts in a loop | `docker compose logs app` — usually a missing/invalid `.env` value or a failed migration |
| `check-wal` failing | `docker compose logs postgres \| grep -i archive`; S3 reachability; instance role; disk (`df -h`) — un-archived WAL accumulates in `pg_wal` |
| No AWS credentials inside containers | IMDSv2 hop limit must be 2 (Terraform sets it in `ec2.tf`; check with `aws ec2 describe-instances --instance-ids … --query 'Reservations[].Instances[].MetadataOptions'`) |
| Session Manager cannot connect | instance role has `AmazonSSMManagedInstanceCore`; outbound HTTPS allowed; on the server `snap services amazon-ssm-agent`; Fleet Manager in the console lists the instance once the agent registers |
| Certificate not issued | DNS A record → Elastic IP; ports 80/443 open in the security group; `docker compose logs caddy` |
| Disk filling | `docker system df`; `docker image prune -a` removes old app images |
