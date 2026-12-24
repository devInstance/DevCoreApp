# syntax=docker/dockerfile:1
#
# Postgres 17 with WAL-G for continuous archiving to S3 (point-in-time recovery).
#
#   docker buildx build --platform linux/arm64 -t devcoreapp/postgres-walg:17-3.0.9 deploy/postgres
#
# Archiving is switched on by the compose file's `command:` (archive_mode / archive_command /
# archive_timeout), not here, so the same image can also run a scratch restore with archiving off.
#
# WAL-G's "pg-22.04" build needs glibc <= 2.34 and links libsodium statically (checked for
# v3.0.9), so it runs on Debian bookworm with nothing else installed. Bump WALG_VERSION and both
# checksums together, from the release's *.tar.gz.sha256 files.

FROM postgres:17-bookworm

ARG TARGETARCH
ARG WALG_VERSION=v3.0.9
ARG WALG_SHA256_AMD64=4f03ee4679db7f660bfd1b2b8291ac5df247cd2ec48074b60c112f4897299f24
ARG WALG_SHA256_ARM64=20191a37ad091a880c25f4cc907e6f0deb7f12bdd8a53fd62dbc7fcbf2eac712

RUN set -eux; \
    case "$TARGETARCH" in \
        amd64) walg_arch=amd64;   walg_sha="$WALG_SHA256_AMD64" ;; \
        arm64) walg_arch=aarch64; walg_sha="$WALG_SHA256_ARM64" ;; \
        *) echo "unsupported TARGETARCH: $TARGETARCH" >&2; exit 1 ;; \
    esac; \
    apt-get update; \
    apt-get install -y --no-install-recommends ca-certificates curl; \
    curl -fsSL -o /tmp/wal-g.tar.gz \
        "https://github.com/wal-g/wal-g/releases/download/${WALG_VERSION}/wal-g-pg-22.04-${walg_arch}.tar.gz"; \
    echo "${walg_sha}  /tmp/wal-g.tar.gz" | sha256sum -c -; \
    tar -xzf /tmp/wal-g.tar.gz -C /tmp; \
    install -m 0755 "/tmp/wal-g-pg-22.04-${walg_arch}" /usr/local/bin/wal-g; \
    rm -rf /tmp/wal-g* /var/lib/apt/lists/*; \
    wal-g --version

# Archive helper: a no-op success when WAL-G is not configured (local runs without S3), so WAL
# does not pile up in pg_wal; otherwise hands the segment to WAL-G (non-zero = Postgres retries).
COPY --chmod=0755 archive-wal.sh /usr/local/bin/archive-wal.sh
