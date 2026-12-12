#!/usr/bin/env bash
# Proves a backup made by backup-postgresql.sh restores: checks its checksums, restores the dump
# into a throwaway PostgreSQL container with no network, counts what came back and removes the
# container. Production is never touched.
#
# Usage: BACKUP_DIR=<dir> scripts/restore-test-postgresql.sh [backup folder]
#   Without an argument it tests the newest backup in BACKUP_DIR.
#
# Environment:
#   BACKUP_DIR        where the backups are (required without an argument)
#   POSTGRES_IMAGE    image of the throwaway server (default postgres:16-alpine, the production one)

set -euo pipefail

POSTGRES_IMAGE="${POSTGRES_IMAGE:-postgres:16-alpine}"

log() { echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) $*"; }
fail() { log "ERROR: $*" >&2; exit 1; }

if [ $# -ge 1 ]; then
  backup="$1"
else
  : "${BACKUP_DIR:?BACKUP_DIR is required when no backup folder is given}"
  backup="$(find "${BACKUP_DIR}" -mindepth 1 -maxdepth 1 -type d \
    -regextype posix-extended -regex '.*/[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{6}Z' | sort -r | head -n 1)"
  [ -n "${backup}" ] || fail "no backups in ${BACKUP_DIR}"
fi
[ -f "${backup}/postgres.dump" ] || fail "${backup} has no postgres.dump"

log "Testing ${backup}"
(cd "${backup}" && sha256sum --check --quiet SHA256SUMS) || fail "checksums do not match"
log "Checksums match"

if [ -f "${backup}/media.tar.gz" ]; then
  photos="$(tar -tzf "${backup}/media.tar.gz" | grep -cv '/$' || true)"
  log "media.tar.gz reads: ${photos} files"
fi

container="rush-restore-test-$(date -u +%Y%m%d%H%M%S)-$$"
trap 'docker rm -f "${container}" > /dev/null 2>&1 || true' EXIT

docker run -d --name "${container}" --network none \
  -e POSTGRES_PASSWORD="$(head -c 24 /dev/urandom | base64 | tr -d '/+=')" \
  -e POSTGRES_DB=restore_test \
  --memory 512m \
  "${POSTGRES_IMAGE}" > /dev/null

# Over TCP: while the image creates the database it runs a first server on the Unix socket only,
# then restarts it. The one that listens on 127.0.0.1 is the final one.
for _ in $(seq 1 90); do
  docker exec "${container}" pg_isready -h 127.0.0.1 -U postgres -d restore_test > /dev/null 2>&1 && break
  sleep 1
done
docker exec "${container}" pg_isready -h 127.0.0.1 -U postgres -d restore_test > /dev/null \
  || fail "the throwaway server did not start"

# Roles live outside the dump. Its grants name roles this server does not have, so they are left
# out (--no-acl); the policies name this one, so it is created.
docker exec "${container}" psql -q -U postgres -d restore_test -c "CREATE ROLE rushorder_app NOLOGIN" > /dev/null

log "Restoring into ${container}"
docker exec -i "${container}" pg_restore -U postgres -d restore_test --no-owner --no-acl --exit-on-error \
  < "${backup}/postgres.dump"

query() { docker exec "${container}" psql -U postgres -d restore_test -tAc "$1"; }
migrations="$(query 'SELECT count(*) FROM "__EFMigrationsHistory"')"
last_migration="$(query 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 1')"
tenants="$(query 'SELECT count(*) FROM tenants')"
orders="$(query 'SELECT count(*) FROM orders')"
tables="$(query "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'")"

[ "${migrations}" -gt 0 ] || fail "the restored database has no migrations"
[ "${tenants}" -gt 0 ] || fail "the restored database has no tenants"

log "Restored: ${tables} tables, ${migrations} migrations (last ${last_migration}), ${tenants} tenants, ${orders} orders"
log "Restore test passed"
