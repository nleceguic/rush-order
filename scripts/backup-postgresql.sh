#!/usr/bin/env bash
# Backs up a running Rush Order Compose stack to a folder on the same server:
#   <BACKUP_DIR>/<UTC timestamp>/postgres.dump    pg_dump in custom format (pg_restore reads it)
#   <BACKUP_DIR>/<UTC timestamp>/media.tar.gz     the dish photos, which only exist in their volume
#   <BACKUP_DIR>/<UTC timestamp>/SHA256SUMS
# and keeps the newest BACKUP_KEEP backups (7 by default), deleting older ones.
#
# Usage: BACKUP_DIR=<dir> scripts/backup-postgresql.sh
#
# Environment:
#   BACKUP_DIR       required, absolute path; created with mode 700 if missing
#   COMPOSE_PROJECT  Compose project to back up (default rush-prod)
#   BACKUP_KEEP      how many backups to keep (default 7)
#
# Needs only the docker CLI: it reads the stack's containers and volumes by their Compose labels.
# Restoring is described in docs/runbooks/disaster-recovery.md; scripts/restore-test-postgresql.sh
# proves a backup restores.

set -euo pipefail

: "${BACKUP_DIR:?BACKUP_DIR is required}"
COMPOSE_PROJECT="${COMPOSE_PROJECT:-rush-prod}"
BACKUP_KEEP="${BACKUP_KEEP:-7}"

log() { echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) $*"; }
fail() { log "ERROR: $*" >&2; exit 1; }

case "${BACKUP_DIR}" in /*) ;; *) fail "BACKUP_DIR must be an absolute path" ;; esac
[[ "${BACKUP_KEEP}" =~ ^[1-9][0-9]*$ ]] || fail "BACKUP_KEEP must be a positive number"

umask 077
mkdir -p "${BACKUP_DIR}"

# Two runs at once (cron and a manual one) would race on the same folder and on the rotation.
exec 9>"${BACKUP_DIR}/.backup.lock"
flock -n 9 || fail "another backup is running"

postgres_container="$(docker ps -q \
  --filter "label=com.docker.compose.project=${COMPOSE_PROJECT}" \
  --filter "label=com.docker.compose.service=postgres")"
[ -n "${postgres_container}" ] || fail "no running postgres container in Compose project ${COMPOSE_PROJECT}"
postgres_image="$(docker inspect --format '{{.Config.Image}}' "${postgres_container}")"
media_volume="${COMPOSE_PROJECT}_api_media"

stamp="$(date -u +%Y-%m-%dT%H%M%SZ)"
target="${BACKUP_DIR}/${stamp}"
partial="${BACKUP_DIR}/.${stamp}.partial"
trap 'rm -rf "${partial}"' EXIT
mkdir "${partial}"

log "Dumping the database of ${COMPOSE_PROJECT}"
docker exec "${postgres_container}" sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' \
  > "${partial}/postgres.dump"

# A dump pg_restore cannot list is not a backup; find out now, not on the day it is needed.
docker exec -i "${postgres_container}" pg_restore --list < "${partial}/postgres.dump" > /dev/null \
  || fail "pg_restore cannot read the dump just taken"

if docker volume inspect "${media_volume}" > /dev/null 2>&1; then
  log "Archiving ${media_volume}"
  docker run --rm --network none -v "${media_volume}:/media:ro" --entrypoint tar "${postgres_image}" \
    -czf - -C /media . > "${partial}/media.tar.gz"
else
  log "No ${media_volume} volume: skipping the photos"
fi

(cd "${partial}" && sha256sum -- * > SHA256SUMS)
mv "${partial}" "${target}"
trap - EXIT

log "Backup written to ${target}:"
ls -l "${target}"

# Rotation: keep the newest BACKUP_KEEP backups. Names sort by date, and only folders this script
# made are considered.
mapfile -t old < <(find "${BACKUP_DIR}" -mindepth 1 -maxdepth 1 -type d \
  -regextype posix-extended -regex '.*/[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{6}Z' | sort -r | tail -n +"$((BACKUP_KEEP + 1))")
for dir in "${old[@]}"; do
  log "Removing old backup ${dir}"
  rm -rf -- "${dir}"
done
