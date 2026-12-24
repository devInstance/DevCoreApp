#!/usr/bin/env bash
# Logical backup: pg_dump (custom format) → encrypted with the WAL-G key → DUMPS_S3_PREFIX.
#
#   dump.sh                 nightly dump (cron: 03:00 UTC)
#   dump.sh pre-deploy      tagged dump, taken by the deploy before a new release starts
#
# Independent of the WAL-G backup chain: restores into any newer Postgres, and lets you pull
# one table back without a full restore (restore-dump.sh). Expired by an S3 lifecycle rule.

SCRIPT_NAME=dump
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

label="${1:-nightly}"
[[ "$label" =~ ^[a-z0-9-]+$ ]] || die "label must be lowercase letters, digits and '-'"

hc_url=""
[[ "$label" == nightly ]] && hc_url="$(env_value HC_DUMP_URL)"
hc_ping "$hc_url" /start

name="$(date -u +%Y%m%dT%H%M%SZ)-${label}.dump"
log "dumping to ${name}"

# -Fc is already compressed, so upload without WAL-G compression (keeps the object name as-is),
# but encrypted. The temp file lives in the container and is removed either way.
if in_postgres bash -c '
    set -euo pipefail
    file="/tmp/$1"
    trap '\''rm -f "$file"'\'' EXIT
    pg_dump -Fc -f "$file" "$PGDATABASE"
    WALG_S3_PREFIX="$DUMPS_S3_PREFIX" wal-g st put --no-compress "$file" "$1"
' _ "$name"; then
    log "dump uploaded: ${name}"
    hc_ping "$hc_url"
else
    hc_ping "$hc_url" /fail
    die "dump failed"
fi
