#!/usr/bin/env bash
# Is WAL archiving keeping up? (cron: every 5 minutes)
#
# Pings HC_WAL_URL only when healthy; if the pings stop, healthchecks.io alerts. Checks:
#   1. WALG_S3_PREFIX is set in the container (otherwise archive-wal.sh silently keeps nothing);
#   2. the backlog of segments waiting to be archived (pg_wal/archive_status/*.ready) is small;
#   3. the last archive attempt did not fail (pg_stat_archiver).
# A quiet database produces no WAL and archives nothing for hours — that is fine, so this
# watches the backlog, not the age of the last archived segment.

SCRIPT_NAME=check-wal
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

MAX_READY="${MAX_READY:-5}"
hc_url="$(env_value HC_WAL_URL)"

report="$(in_postgres bash -c '
    set -euo pipefail
    echo "prefix=${WALG_S3_PREFIX:-}"
    echo "ready=$(find "$PGDATA/pg_wal/archive_status" -name "*.ready" | wc -l)"
    psql -XAtq -c "select
        coalesce(archived_count, 0),
        coalesce(failed_count, 0),
        coalesce(last_archived_wal, '\''-'\''),
        coalesce(to_char(last_archived_time at time zone '\''UTC'\'', '\''YYYY-MM-DD HH24:MI:SS'\'') || '\'' UTC'\'', '\''-'\''),
        (last_failed_time is not null and (last_archived_time is null or last_failed_time > last_archived_time))
      from pg_stat_archiver" | sed "s/^/archiver=/"
')" || { hc_ping "$hc_url" /fail; die "cannot query the postgres container"; }

prefix="$(sed -n 's/^prefix=//p' <<<"$report")"
ready="$(sed -n 's/^ready=//p' <<<"$report")"
IFS='|' read -r archived failed last_wal last_time failing <<<"$(sed -n 's/^archiver=//p' <<<"$report")"

status="archived=${archived} failed=${failed} last=${last_wal} at ${last_time} backlog=${ready}"

problem=""
[[ -n "$prefix" ]] || problem="WALG_S3_PREFIX is not set in the postgres container"
[[ -z "$problem" && "$ready" -gt "$MAX_READY" ]] && problem="${ready} WAL segments waiting to be archived"
[[ -z "$problem" && "$failing" == "t" ]] && problem="last archive attempt failed"

if [[ -n "$problem" ]]; then
    hc_ping "$hc_url" /fail
    die "${problem} (${status})"
fi

log "ok (${status})"
hc_ping "$hc_url"
