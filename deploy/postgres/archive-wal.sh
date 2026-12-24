#!/usr/bin/env bash
# Postgres archive_command: archive_command = '/usr/local/bin/archive-wal.sh %p'
#
# With WALG_S3_PREFIX set, ships the segment with WAL-G; a non-zero exit makes Postgres keep the
# segment and retry, so nothing is lost while S3 is unreachable (watch disk space — see
# check-wal.sh). Without WALG_S3_PREFIX (local runs) it reports success and keeps nothing.
set -euo pipefail

if [[ -z "${WALG_S3_PREFIX:-}" ]]; then
    exit 0
fi

exec /usr/local/bin/wal-g wal-push "$1"
