#!/usr/bin/env bash
# Deploys one release of the app on the server. The release pipeline (azure-pipelines-release.yml)
# runs it over SSM as root, right after unpacking that release's deploy bundle into /opt/devcoreapp.
# By hand (also the rollback: pass the previous tag):
#
#   sudo /opt/devcoreapp/deploy.sh v0.1.1
#
# Steps: pull the image (fails before anything changes if the tag is not in ECR) → pre-deploy
# dump → TAG=<tag> in .env → docker compose up -d → wait until the app container is healthy.
# The app applies pending migrations on start. If it does not become healthy, the script prints
# the logs and the rollback command and exits non-zero; it does not roll back by itself, because
# a migration the old code cannot read needs a database restore first (RUNBOOK.md section 3).

set -euo pipefail

cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")"

log() { echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) [deploy] $*"; }
die() { log "ERROR: $*" >&2; exit 1; }

tag="${1:-}"
[[ -n "$tag" ]] || die "usage: deploy.sh <image tag, e.g. v0.1.1>"
[[ "$tag" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || die "invalid tag: $tag"
[[ -f .env ]] || die "no .env in $(pwd) (RUNBOOK.md section 2)"
[[ "$(id -u)" == 0 ]] || die "run as root"

# Executable bits do not survive every route the bundle takes.
chmod +x deploy.sh backup/*.sh

# Keep the installed backup jobs in step with the bundle (installed by hand the first time).
if [[ -f /etc/cron.d/devcoreapp-backup ]] && ! cmp -s backup/devcoreapp-backup.cron /etc/cron.d/devcoreapp-backup; then
    install -m 644 backup/devcoreapp-backup.cron /etc/cron.d/devcoreapp-backup
    log "updated /etc/cron.d/devcoreapp-backup"
fi

previous="$(sed -nE 's/^TAG=([^[:space:]#]*).*/\1/p' .env | tail -n1)"
log "deploying ${tag} (running: ${previous:-none})"

# The shell's TAG wins over .env in compose interpolation: pull without touching .env yet.
TAG="$tag" docker compose pull --quiet app

backup/dump.sh pre-deploy

if grep -qE '^TAG=' .env; then
    sed -i -E "s/^TAG=.*/TAG=${tag}/" .env
else
    echo "TAG=${tag}" >> .env
fi

# Recreates the app (new TAG) and any service whose compose definition changed with the bundle.
docker compose up -d

log "waiting for the app to become healthy"
status=""
for _ in $(seq 1 60); do
    id="$(docker compose ps -q app)"
    status="$( [[ -n "$id" ]] && docker inspect --format '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' "$id" || echo missing)"
    [[ "$status" == healthy ]] && break
    [[ "$status" == unhealthy || "$status" == exited || "$status" == dead ]] && break
    sleep 5
done

if [[ "$status" != healthy ]]; then
    docker compose logs --tail 100 app || true
    log "ERROR: app is ${status:-unknown} after deploying ${tag}"
    [[ -n "$previous" && "$previous" != "$tag" ]] && \
        log "rollback: sudo /opt/devcoreapp/deploy.sh ${previous}   (restore first if a migration ran; RUNBOOK.md section 5)"
    exit 1
fi

# Old images stay in ECR (last 20): drop local ones unused for two weeks.
docker image prune -af --filter "until=336h" > /dev/null || true

log "deployed ${tag} (previous: ${previous:-none})"
