#!/usr/bin/env bash
# Nightly full base backup with WAL-G (cron: 02:00 UTC).
#
# A base backup is the starting point of every point-in-time restore: restore = this backup +
# the archived WAL after it. Old backups are NOT deleted here — the instance role has no
# s3:DeleteObject on the backups bucket; an S3 lifecycle rule expires them (see RUNBOOK.md).

SCRIPT_NAME=base-backup
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

hc_url="$(env_value HC_BASE_BACKUP_URL)"
hc_ping "$hc_url" /start
log "starting base backup"

if in_postgres bash -c 'wal-g backup-push "$PGDATA"'; then
    log "base backup finished"
    in_postgres wal-g backup-list 2>/dev/null | tail -n 3 || true
    hc_ping "$hc_url"
else
    hc_ping "$hc_url" /fail
    die "wal-g backup-push failed"
fi
