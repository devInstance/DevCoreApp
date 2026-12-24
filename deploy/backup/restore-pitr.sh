#!/usr/bin/env bash
# Point-in-time restore of the LIVE database from WAL-G (base backup + archived WAL).
#
#   restore-pitr.sh --list                                   show base backups
#   restore-pitr.sh --yes "2026-12-03 14:32:00+00"          restore to that moment
#   restore-pitr.sh --yes "2026-12-03 14:32:00+00" base_000000010000000000000042
#   restore-pitr.sh --yes latest                            replay all archived WAL (lost disk)
#
# The base backup used (LATEST by default) must have FINISHED BEFORE the target time; pick an
# older one from --list when restoring further back.
#
# What it does: stops app and postgres; moves the current data directory aside (kept as
# pgdata.before-restore-<timestamp> in the same volume — delete it once satisfied); fetches the
# base backup; sets recovery settings; starts postgres, which replays WAL up to the target and
# promotes; clears the recovery settings; starts the app; takes a fresh base backup.
#
# Recovery follows the base backup's own timeline (recovery_target_timeline = current), not
# Postgres' default "latest": after an earlier restore was undone, the archive holds a newer,
# abandoned timeline, and following it fails with "requested timeline N is not a child of this
# server's history". Every restore ends with a fresh base backup, so LATEST is always on the
# live timeline.
# Downtime: the whole restore. Disk: the volume holds the old and the restored copy.

SCRIPT_NAME=restore-pitr
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

if [[ "${1:-}" == "--list" ]]; then
    in_postgres wal-g backup-list --detail
    exit 0
fi

[[ "${1:-}" == "--yes" ]] || die "this replaces the live database; run with --yes <target-time|latest> [backup-name] (or --list)"
target="${2:-}"
backup="${3:-LATEST}"
[[ -n "$target" ]] || die "missing target time (e.g. \"2026-12-03 14:32:00+00\") or 'latest'"
[[ "$target" == latest || "$target" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}[\ T][0-9:]{8}([.][0-9]+)?([+-][0-9:]+|Z|\ UTC)$ ]] \
    || die "target time must include a UTC offset, e.g. \"2026-12-03 14:32:00+00\""

stamp="$(date -u +%Y%m%dT%H%M%SZ)"
log "restoring backup ${backup} to target '${target}'"

log "stopping app and postgres"
compose stop app postgres

log "fetching base backup into a fresh data directory"
compose run --rm --no-deps -T -u postgres --entrypoint bash postgres -c '
    set -euo pipefail
    target="$1"; backup="$2"; stamp="$3"
    if [[ -d "$PGDATA" ]]; then
        mv "$PGDATA" "${PGDATA}.before-restore-${stamp}"
    fi
    mkdir -p "$PGDATA" && chmod 700 "$PGDATA"
    wal-g backup-fetch "$PGDATA" "$backup"
    touch "$PGDATA/recovery.signal"
    {
        echo "restore_command = '\''wal-g wal-fetch %f %p'\''"
        echo "recovery_target_action = '\''promote'\''"
        echo "recovery_target_timeline = '\''current'\''"
        if [[ "$target" != latest ]]; then
            echo "recovery_target_time = '\''${target}'\''"
        fi
    } >> "$PGDATA/postgresql.auto.conf"
' _ "$target" "$backup" "$stamp"

log "starting postgres; replaying WAL (watch: docker compose logs -f postgres)"
compose up -d postgres

deadline=$((SECONDS + 3600))
until [[ "$(in_postgres psql -XAtq -c 'select pg_is_in_recovery()' 2>/dev/null || true)" == "f" ]]; do
    if (( SECONDS > deadline )); then
        die "postgres did not finish recovery within an hour; check 'docker compose logs postgres'. Previous data: pgdata.before-restore-${stamp}"
    fi
    if [[ "$(compose ps --status running -q postgres)" == "" ]]; then
        die "postgres stopped during recovery (target beyond the archived WAL?); see 'docker compose logs postgres'. Previous data: pgdata.before-restore-${stamp}"
    fi
    sleep 5
done
log "recovery finished and promoted"

in_postgres psql -XAtq \
    -c "alter system reset restore_command" \
    -c "alter system reset recovery_target_time" \
    -c "alter system reset recovery_target_action" \
    -c "alter system reset recovery_target_timeline" \
    -c "select pg_reload_conf()" >/dev/null

log "starting app"
compose up -d app

log "taking a fresh base backup of the restored database (new timeline)"
"$(dirname "${BASH_SOURCE[0]}")/base-backup.sh" || log "warning: base backup failed; run base-backup.sh by hand"

log "done. Check the app, then remove the old copy:"
log "  docker compose exec -u postgres postgres rm -rf /var/lib/postgresql/data/pgdata.before-restore-${stamp}"
