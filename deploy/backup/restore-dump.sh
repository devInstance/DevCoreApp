#!/usr/bin/env bash
# Restore a logical dump into a NEW database next to the live one. Never touches the live DB.
#
#   restore-dump.sh --list                         list dumps in DUMPS_S3_PREFIX
#   restore-dump.sh 20261203T030000Z-nightly.dump  restore into database restore_<timestamp>
#   restore-dump.sh <dump> devcoreapp_copy            ... into a database of your choice (must not exist)
#
# Use it to copy one table back, compare data, or check a dump. Afterwards:
#   docker compose exec -u postgres postgres dropdb <database>

SCRIPT_NAME=restore-dump
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

if [[ "${1:-}" == "--list" || -z "${1:-}" ]]; then
    in_postgres bash -c 'WALG_S3_PREFIX="$DUMPS_S3_PREFIX" wal-g st ls'
    exit 0
fi

dump="$1"
database="${2:-restore_$(date -u +%Y%m%dT%H%M%SZ | tr 'A-Z' 'a-z')}"
[[ "$dump" =~ ^[A-Za-z0-9._-]+$ ]] || die "unexpected dump name: $dump"
[[ "$database" =~ ^[a-z_][a-z0-9_]*$ ]] || die "database name must be lowercase letters, digits and '_'"

log "restoring ${dump} into new database ${database}"
in_postgres bash -c '
    set -euo pipefail
    dump="$1"; database="$2"
    file="/tmp/${dump}"
    trap '\''rm -f "$file"'\'' EXIT
    WALG_S3_PREFIX="$DUMPS_S3_PREFIX" wal-g st get "$dump" "$file"
    createdb "$database"
    pg_restore --no-owner --exit-on-error -d "$database" "$file"
' _ "$dump" "$database"

log "done: database ${database}"
