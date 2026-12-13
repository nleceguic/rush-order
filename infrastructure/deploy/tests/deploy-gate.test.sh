#!/usr/bin/env bash
# Runs deploy-gate.sh and healthwatch.sh against stand-ins for docker, git and curl, in a
# temporary folder. Nothing on the machine is touched.
#
#   infrastructure/deploy/tests/deploy-gate.test.sh
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
gate=$here/../deploy-gate.sh
watch=$here/../healthwatch.sh
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
passed=0

sha() { printf '%040d' "$1"; }

setup() {
  rm -rf -- "${work:?}"/*
  mkdir -p "$work/home/app/scripts" "$work/bin" "$work/state" "$work/backups"
  export RUSH_HOME=$work/home RUSH_BACKUP_DIR=$work/backups RUSH_WAIT_SECONDS=1 RUSH_HEALTH_ATTEMPTS=2 RUSH_HEALTH_INTERVAL=0
  export STUB=$work/state PATH=$work/bin:$PATH
  printf 'RUSH_DOMAIN=example.org\nRUSH_VERSION=0.26.0\nTELEGRAM_BOT_TOKEN=123:abc\nTELEGRAM_CHAT_ID=42\n' > "$RUSH_HOME/.env.production"
  # shellcheck disable=SC2016 # expanded by the stub when it runs
  printf '#!/bin/sh\necho backup >> "$STUB/calls"\n' > "$RUSH_HOME/app/scripts/backup-postgresql.sh"
  chmod +x "$RUSH_HOME/app/scripts/backup-postgresql.sh"
  sha 26 > "$STUB/head"
  : > "$STUB/calls"; : > "$STUB/broken"; : > "$STUB/tags"

  # git: tags listed in $STUB/tags exist; their commit is the version's digits.
  cat > "$work/bin/git" <<'STUB'
#!/usr/bin/env bash
shift 2  # -C <dir>
[[ $1 == -c ]] && shift 2
case $1 in
  fetch) ref=${*: -1}; tag=${ref%%:*}; tag=${tag#refs/tags/}; grep -qx "$tag" "$STUB/tags" ;;
  rev-parse)
    if [[ $2 == HEAD ]]; then cat "$STUB/head"; else v=${2#refs/tags/v}; v=${v%%^*}; printf '%040d\n' "$((10#${v//[^0-9]/}))"; fi ;;
  checkout) echo "${@: -1}" > "$STUB/head"; echo "checkout ${@: -1}" >> "$STUB/calls" ;;
esac
STUB
  # docker compose: "up" makes RUSH_VERSION the running one; versions in $STUB/broken never get healthy.
  cat > "$work/bin/docker" <<'STUB'
#!/usr/bin/env bash
args=" $* "
if [[ $args == *" up "* ]]; then
  echo "up $RUSH_VERSION" >> "$STUB/calls"
  echo "$RUSH_VERSION" > "$STUB/running"
  ! grep -qx "$RUSH_VERSION" "$STUB/broken"
elif [[ $args == *" pull "* ]]; then
  echo "pull $RUSH_VERSION" >> "$STUB/calls"
fi
STUB
  # curl: healthy unless the running version is broken, or $STUB/down exists.
  cat > "$work/bin/curl" <<'STUB'
#!/usr/bin/env bash
if [[ " $* " == *" -K - "* ]]; then cat > /dev/null; echo "telegram ${*: -1}" >> "$STUB/calls"; exit 0; fi
[[ ! -e $STUB/down ]] || exit 22
! grep -qx "$(cat "$STUB/running" 2>/dev/null)" "$STUB/broken"
STUB
  chmod +x "$work/bin/"*
}

run_gate() { SSH_ORIGINAL_COMMAND=$1 "$gate" > "$work/out" 2>&1; }
expect_exit() {
  local want=$1 cmd=$2 got=0
  run_gate "$cmd" || got=$?
  [[ $got == "$want" ]] || { echo "FAIL: '$cmd' exited $got, expected $want"; cat "$work/out"; exit 1; }
}
expect_state() {
  local file=$1 want=$2 got
  got=$(cat "$RUSH_HOME/$file" 2>/dev/null || true)
  [[ $got == "$want" ]] || { echo "FAIL: $file is '$got', expected '$want'"; cat "$work/out"; exit 1; }
}
ok() { passed=$((passed + 1)); echo "ok - $1"; }

# ─── Only the two requests pass ───────────────────────────────────────────────
setup
for bad in "" "deploy" "deploy 1.0.0" "deploy v1.0" "deploy v01.0.0" "deploy v1.0.0;id" "deploy v1.0.0 && id" \
           $'deploy v1.0.0\nid' "deploy v1.0.0-" "deploy v1.0.0-rc_1" "rollback now" "ROLLBACK" "bash" "deploy v1.0.0-\$(id)"; do
  expect_exit 2 "$bad"
done
[[ ! -s $STUB/calls ]] || { echo "FAIL: a refused request reached docker or git"; exit 1; }
ok "anything but \"deploy vX.Y.Z\" and \"rollback\" is refused before touching anything"

# ─── A healthy deployment ─────────────────────────────────────────────────────
setup
echo v0.9.0-rc1 >> "$STUB/tags"
expect_exit 0 "deploy v0.9.0-rc1"
expect_state current-version "0.9.0-rc1 $(sha 901)"
expect_state previous-version "0.26.0 $(sha 26)"
if ! grep -q '^backup$' "$STUB/calls" || ! grep -q '^pull 0.9.0-rc1$' "$STUB/calls"; then echo "FAIL: no backup or pull"; exit 1; fi
ok "a healthy version becomes current and the one before is kept"

# ─── An unhealthy deployment goes back on its own ─────────────────────────────
echo v0.9.1 >> "$STUB/tags"
echo 0.9.1 >> "$STUB/broken"
expect_exit 1 "deploy v0.9.1"
expect_state current-version "0.9.0-rc1 $(sha 901)"
[[ $(cat "$STUB/running") == 0.9.0-rc1 && $(cat "$STUB/head") == "$(sha 901)" ]] \
  || { echo "FAIL: 0.9.0-rc1 is not running again"; exit 1; }
ok "a version that never gets healthy is replaced by the one that ran before"

# ─── Unknown tags change nothing ──────────────────────────────────────────────
expect_exit 1 "deploy v9.9.9"
expect_state current-version "0.9.0-rc1 $(sha 901)"
ok "a tag that does not exist changes nothing"

# ─── rollback ─────────────────────────────────────────────────────────────────
expect_exit 0 "rollback"
expect_state current-version "0.26.0 $(sha 26)"
expect_state previous-version "0.9.0-rc1 $(sha 901)"
[[ $(cat "$STUB/running") == 0.26.0 ]] || { echo "FAIL: 0.26.0 is not running"; exit 1; }
ok "rollback goes back to the previous version, and a second rollback would return"

# ─── Concurrent deployments ───────────────────────────────────────────────────
exec 8>"$RUSH_HOME/.deploy.lock"; flock 8
expect_exit 75 "rollback"
exec 8>&-
ok "a second deployment while one runs is refused"

# ─── The health watcher: one alert per outage, one when it recovers ──────────
setup
: > "$STUB/running"
touch "$STUB/down"
"$watch" > /dev/null; "$watch" > /dev/null; "$watch" > /dev/null
[[ $(grep -c '^telegram' "$STUB/calls") == 1 ]] || { echo "FAIL: expected one alert"; cat "$STUB/calls"; exit 1; }
grep -q 'no responde' "$STUB/calls" || { echo "FAIL: the alert says nothing about the outage"; exit 1; }
rm "$STUB/down"
"$watch" > /dev/null; "$watch" > /dev/null
if [[ $(grep -c '^telegram' "$STUB/calls") != 2 ]] || ! grep -q 'vuelve a responder' "$STUB/calls"; then
  echo "FAIL: expected one recovery message"; cat "$STUB/calls"; exit 1
fi
touch "$STUB/down"; "$watch" > /dev/null; rm "$STUB/down"; "$watch" > /dev/null
[[ $(grep -c '^telegram' "$STUB/calls") == 2 ]] || { echo "FAIL: a single failure alerted"; exit 1; }
ok "two failures in a row alert once, recovery is announced once, a single failure is ignored"

echo "$passed passed"
