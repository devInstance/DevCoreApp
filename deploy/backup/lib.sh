#!/usr/bin/env bash
# Shared helpers for the backup scripts. Sourced, not run.
#
# The scripts run on the host (cron, or by hand) and work through `docker compose exec` into the
# postgres container, which already has WAL-G, the S3 settings and the encryption key in its
# environment. The host needs only docker and curl.
#
# Environment overrides:
#   APP_DIR           folder with docker-compose.yml (default: this script's parent folder)
#   APP_ENV_FILE      env file (default: $APP_DIR/.env)
#   APP_COMPOSE_ARGS  extra compose arguments, e.g. for the local trial:
#                         "-f docker-compose.local.yml --env-file .env.local"

set -euo pipefail

APP_DIR="${APP_DIR:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)}"
APP_ENV_FILE="${APP_ENV_FILE:-$APP_DIR/.env}"
cd "$APP_DIR"

SCRIPT_NAME="${SCRIPT_NAME:-$(basename "$0" .sh)}"

log() {
    echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) [$SCRIPT_NAME] $*"
}

die() {
    log "ERROR: $*" >&2
    exit 1
}

# Reads KEY=value from the env file without sourcing it (compose syntax is not bash syntax).
env_value() {
    local key="$1"
    [[ -f "$APP_ENV_FILE" ]] || return 0
    grep -E "^${key}=" "$APP_ENV_FILE" | tail -n1 | cut -d= -f2- \
        | sed -E 's/[[:space:]]+#.*$//; s/^"(.*)"$/\1/; s/^'"'"'(.*)'"'"'$/\1/'
}

compose() {
    # shellcheck disable=SC2086 # APP_COMPOSE_ARGS is a list of words on purpose
    docker compose -f docker-compose.yml ${APP_COMPOSE_ARGS:-} --env-file "$APP_ENV_FILE" "$@"
}

# Runs a command in the postgres container as the postgres OS user (owner of PGDATA).
in_postgres() {
    compose exec -T -u postgres postgres "$@"
}

# healthchecks.io-style ping: hc_ping <url> [""|/start|/fail]. Never fails the caller.
hc_ping() {
    local url="$1" suffix="${2:-}"
    [[ -n "$url" ]] || return 0
    curl -fsS -m 10 --retry 3 -o /dev/null "${url}${suffix}" || log "warning: ping to ${url}${suffix} failed"
}
