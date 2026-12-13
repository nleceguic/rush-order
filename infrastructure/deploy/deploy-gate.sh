#!/usr/bin/env bash
# The only command the deployment key can run on the server. authorized_keys forces it, so
# whatever the client asks for arrives in SSH_ORIGINAL_COMMAND, and only two requests pass:
#
#   deploy vX.Y.Z[-pre]   check out tag vX.Y.Z, pull its images, start them, wait for /health;
#                         if they do not come up healthy, go back to the version that was running
#   rollback              go back to the version that ran before the current one
#
# State, next to the stack:
#   current-version    "<version> <commit>" of what runs now
#   previous-version   the same for what ran before it
#
# Installed by hand, not run from the checkout, so a tag cannot change the gate it goes through:
#   install -m 755 <checkout>/infrastructure/deploy/deploy-gate.sh /opt/rush-order/bin/deploy-gate.sh
set -euo pipefail
umask 027

RUSH_HOME=${RUSH_HOME:-/opt/rush-order}
APP_DIR=${RUSH_APP_DIR:-$RUSH_HOME/app}
ENV_FILE=${RUSH_ENV_FILE:-$RUSH_HOME/.env.production}
BACKUP_DIR=${RUSH_BACKUP_DIR:-/var/backups/rush-order}
CURRENT_FILE=$RUSH_HOME/current-version
PREVIOUS_FILE=$RUSH_HOME/previous-version
WAIT_SECONDS=${RUSH_WAIT_SECONDS:-300}
HEALTH_ATTEMPTS=${RUSH_HEALTH_ATTEMPTS:-12}
HEALTH_INTERVAL=${RUSH_HEALTH_INTERVAL:-5}

log() { printf '%s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*"; }
fail() { log "ERROR: $*" >&2; exit "${2:-1}"; }

# ─── What was asked ───────────────────────────────────────────────────────────
# Semantic versions only: no leading zeros, an optional pre-release of letters, digits and dots.
# Bash anchors ^ and $ to the whole string, so a second line can never ride along.
request=${SSH_ORIGINAL_COMMAND:-}
semver='(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})(-[0-9A-Za-z]{1,20}(\.[0-9A-Za-z]{1,20}){0,3})?'
if [[ ${#request} -le 64 && $request =~ ^deploy\ v($semver)$ ]]; then
  action=deploy
  target_version=${BASH_REMATCH[1]}
elif [[ $request == rollback ]]; then
  action=rollback
else
  # Not echoed back: whatever was sent is not worth reflecting into a log or a terminal.
  fail "refused: only \"deploy vX.Y.Z\" and \"rollback\" are accepted" 2
fi

# One deployment at a time: a second tag pushed while the first deploys waits for nothing.
exec 9>"$RUSH_HOME/.deploy.lock"
flock -n 9 || fail "another deployment is running" 75

rush_domain=$(sed -n 's/^RUSH_DOMAIN=//p' "$ENV_FILE" | tail -n 1 | tr -d '"'"'"' \r')
[[ $rush_domain =~ ^[A-Za-z0-9.-]+$ ]] || fail "RUSH_DOMAIN is missing or not a host name in $ENV_FILE"

compose() {
  local version=$1
  shift
  RUSH_VERSION=$version docker compose -f "$APP_DIR/docker-compose.prod.yml" --env-file "$ENV_FILE" "$@"
}

# Prints "<version> <commit>" from a state file. Returns 1 when there is none, 2 when it is damaged.
read_state() {
  [[ -s $1 ]] || return 1
  local version commit
  read -r version commit < "$1"
  if [[ ! $version =~ ^$semver$ || ! $commit =~ ^[0-9a-f]{40}$ ]]; then
    log "ERROR: $1 does not hold \"<version> <commit>\"" >&2
    return 2
  fi
  printf '%s %s\n' "$version" "$commit"
}

checkout() {
  git -C "$APP_DIR" -c advice.detachedHead=false checkout --quiet --detach "$1"
}

# Through Caddy, as a visitor would arrive, but without depending on DNS: the certificate and the
# proxy are part of what a deployment can break.
healthy() {
  local attempt
  for ((attempt = 1; attempt <= HEALTH_ATTEMPTS; attempt++)); do
    if curl -fsS --max-time 10 --resolve "api.$rush_domain:443:127.0.0.1" "https://api.$rush_domain/health" > /dev/null \
      && curl -fsS --max-time 10 --resolve "app.$rush_domain:443:127.0.0.1" "https://app.$rush_domain/healthz" > /dev/null; then
      return 0
    fi
    sleep "$HEALTH_INTERVAL"
  done
  return 1
}

# Starts <version> from <commit> and reports whether it came up healthy. Called as a condition,
# where set -e does not apply, so every step checks its own result.
start() {
  local version=$1 commit=$2 pull=$3
  checkout "$commit" || return 1
  if [[ $pull == pull ]]; then
    compose "$version" pull --quiet api api-keys pwa || return 1
  fi
  # Never builds: on a shared server a build would take the memory the running services need.
  compose "$version" up -d --no-build --remove-orphans --wait --wait-timeout "$WAIT_SECONDS" || return 1
  healthy
}

report_failure() {
  local version=$1
  log "version $version is not healthy; state of the stack:"
  compose "$version" ps --all || true
  compose "$version" logs --no-color --tail 60 api || true
}

# ─── Where we are ─────────────────────────────────────────────────────────────
state=0
current=$(read_state "$CURRENT_FILE") || state=$?
(( state != 2 )) || exit 1
if (( state == 1 )); then
  # The first deployment through the gate: what runs is whatever the checkout holds, at the
  # version .env.production names.
  first_version=$(sed -n 's/^RUSH_VERSION=//p' "$ENV_FILE" | tail -n 1 | tr -d '"'"'"' \r')
  [[ $first_version =~ ^$semver$ ]] || fail "no $CURRENT_FILE and no RUSH_VERSION in $ENV_FILE to start from"
  current="$first_version $(git -C "$APP_DIR" rev-parse HEAD)"
fi
read -r current_version current_commit <<< "$current"

if [[ $action == rollback ]]; then
  previous=$(read_state "$PREVIOUS_FILE") || fail "there is no previous version to go back to"
  read -r target_version target_commit <<< "$previous"
  log "rolling back from $current_version to $target_version"
  if start "$target_version" "$target_commit" nopull; then
    printf '%s\n' "$current" > "$PREVIOUS_FILE"
    printf '%s %s\n' "$target_version" "$target_commit" > "$CURRENT_FILE"
    log "rolled back: $target_version is running"
    exit 0
  fi
  report_failure "$target_version"
  log "the rollback did not come up healthy; starting $current_version again"
  start "$current_version" "$current_commit" nopull || fail "neither $target_version nor $current_version is healthy: needs a person" 3
  fail "rollback failed; $current_version is running again" 1
fi

# ─── Deploy ───────────────────────────────────────────────────────────────────
log "deploying $target_version (running: $current_version)"
git -C "$APP_DIR" fetch --quiet --force origin "refs/tags/v$target_version:refs/tags/v$target_version" \
  || fail "tag v$target_version is not in the repository"
target_commit=$(git -C "$APP_DIR" rev-parse "refs/tags/v$target_version^{commit}")

# A copy before anything changes: a new version may migrate the database, and going back to the
# previous code does not undo a migration.
BACKUP_DIR=$BACKUP_DIR COMPOSE_PROJECT=rush-prod "$APP_DIR/scripts/backup-postgresql.sh" \
  || fail "the backup before deploying failed; nothing was changed"

if start "$target_version" "$target_commit" pull; then
  if [[ $current_version != "$target_version" ]]; then
    printf '%s\n' "$current" > "$PREVIOUS_FILE"
  fi
  printf '%s %s\n' "$target_version" "$target_commit" > "$CURRENT_FILE"
  log "deployed: $target_version is running and healthy"
  exit 0
fi

report_failure "$target_version"
log "going back to $current_version"
if start "$current_version" "$current_commit" nopull; then
  printf '%s\n' "$current" > "$CURRENT_FILE"
  fail "$target_version was not healthy; $current_version is running again" 1
fi
report_failure "$current_version"
fail "$target_version was not healthy and $current_version did not come back either: needs a person" 3
