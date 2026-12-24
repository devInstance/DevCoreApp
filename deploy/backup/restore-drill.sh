#!/usr/bin/env bash
# Monthly restore drill: prove the WAL-G backups restore, without touching the live database.
#
#   restore-drill.sh
#
# Restores the LATEST base backup plus all archived WAL into a throwaway container (data in the
# container's own /tmp, archiving off, no network listener), then prints row counts next to the
# live database's and how long the restore took. Write that time into RUNBOOK.md's drill log.
# Exits non-zero if the restore fails or the counts are far apart.

SCRIPT_NAME=restore-drill
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

# Tables every install has. Counts may differ slightly: the live DB keeps changing.
COUNT_SQL='select (select count(*) from "AspNetUsers") as users,
                  (select count(*) from "Organizations") as organizations,
                  (select count(*) from "AuditLogs") as audit_rows,
                  (select coalesce(max("ChangedAt")::text, '\''-'\'') from "AuditLogs") as last_change'

started=$SECONDS
log "restoring LATEST into a scratch container"

drill="$(compose run --rm --no-deps -T -u postgres --entrypoint bash postgres -c '
    set -euo pipefail
    export PGDATA=/tmp/drill
    mkdir -p "$PGDATA" && chmod 700 "$PGDATA"
    wal-g backup-fetch "$PGDATA" LATEST >&2
    touch "$PGDATA/recovery.signal"
    {
        echo "restore_command = '\''wal-g wal-fetch %f %p'\''"
        echo "recovery_target_action = '\''promote'\''"
        # Follow the timeline of the base backup, not the newest one in the archive (see restore-pitr.sh).
        echo "recovery_target_timeline = '\''current'\''"
    } >> "$PGDATA/postgresql.auto.conf"
    pg_ctl -D "$PGDATA" -w -t 3600 -l /tmp/drill.log \
        -o "-c archive_mode=off -c listen_addresses=localhost -c unix_socket_directories=/tmp -p 5433" start >&2 \
        || { cat /tmp/drill.log >&2; exit 1; }
    psql -h /tmp -p 5433 -XAtq -F "|" -c "$1"
    pg_ctl -D "$PGDATA" -m fast stop >&2
' _ "$COUNT_SQL")" || die "restore failed — the backups are NOT restorable; investigate now"

elapsed=$((SECONDS - started))
live="$(in_postgres psql -XAtq -F '|' -c "$COUNT_SQL")"

IFS='|' read -r d_users d_orgs d_audit d_last <<<"$drill"
IFS='|' read -r l_users l_orgs l_audit l_last <<<"$live"

printf '%-14s %12s %12s\n' "" "restored" "live"
printf '%-14s %12s %12s\n' "users" "$d_users" "$l_users"
printf '%-14s %12s %12s\n' "organizations" "$d_orgs" "$l_orgs"
printf '%-14s %12s %12s\n' "audit rows" "$d_audit" "$l_audit"
printf '%-14s %s | %s\n' "last change" "$d_last" "$l_last"
log "restore took ${elapsed}s"

# Users and organizations change rarely: a mismatch beyond a handful means the backup is stale.
diff=$(( l_users - d_users )); diff=${diff#-}
(( diff <= 5 )) || die "user counts differ by ${diff}: the restored copy looks stale"
log "drill passed"
