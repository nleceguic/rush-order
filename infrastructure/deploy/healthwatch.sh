#!/usr/bin/env bash
# Checks the public /health every time cron runs it (every 5 minutes) and writes to Telegram:
# once when it has failed twice in a row, once when it answers again. Nothing in between.
#
#   */5 * * * * /opt/rush-order/bin/healthwatch.sh >> /opt/rush-order/logs/healthwatch.log 2>&1
#
# TELEGRAM_BOT_TOKEN and TELEGRAM_CHAT_ID come from .env.production, like RUSH_DOMAIN.
set -euo pipefail
umask 077

RUSH_HOME=${RUSH_HOME:-/opt/rush-order}
ENV_FILE=${RUSH_ENV_FILE:-$RUSH_HOME/.env.production}
STATE_FILE=${RUSH_HEALTHWATCH_STATE:-$RUSH_HOME/healthwatch.state}
FAILURES_BEFORE_ALERT=2
TELEGRAM_API=${TELEGRAM_API:-https://api.telegram.org}

log() { printf '%s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*"; }

setting() { sed -n "s/^$1=//p" "$ENV_FILE" | tail -n 1 | tr -d '"'"'"' \r'; }

rush_domain=$(setting RUSH_DOMAIN)
bot_token=$(setting TELEGRAM_BOT_TOKEN)
chat_id=$(setting TELEGRAM_CHAT_ID)
[[ $rush_domain =~ ^[A-Za-z0-9.-]+$ ]] || { log "RUSH_DOMAIN is missing in $ENV_FILE"; exit 1; }
[[ -n $bot_token && -n $chat_id ]] || { log "TELEGRAM_BOT_TOKEN or TELEGRAM_CHAT_ID is missing in $ENV_FILE"; exit 1; }

# Overlapping runs (a slow check and the next cron tick) would both count the same failure.
exec 9>"$STATE_FILE.lock"
flock -n 9 || exit 0

failures=0
alerted=no
if [[ -s $STATE_FILE ]]; then read -r failures alerted < "$STATE_FILE" || true; fi
[[ $failures =~ ^[0-9]+$ ]] || failures=0
[[ $alerted == yes ]] || alerted=no

# The token goes in curl's config on stdin, not on the command line, where any user of the
# server could read it in the process list.
send() {
  printf 'url = "%s/bot%s/sendMessage"\n' "$TELEGRAM_API" "$bot_token" \
    | curl -fsS --max-time 15 -K - --data-urlencode "chat_id=$chat_id" --data-urlencode "text=$1" > /dev/null
}

url="https://api.$rush_domain/health"
if curl -fsS --max-time 20 -o /dev/null "$url"; then
  if [[ $alerted == yes ]]; then
    if send "Rush Order vuelve a responder: $url"; then alerted=no; else log "could not send the recovery message"; fi
  else
    alerted=no
  fi
  failures=0
else
  failures=$((failures + 1))
  log "health check failed ($failures in a row): $url"
  if (( failures >= FAILURES_BEFORE_ALERT )) && [[ $alerted == no ]]; then
    if send "Rush Order no responde desde hace $failures comprobaciones: $url"; then alerted=yes; else log "could not send the alert"; fi
  fi
fi

printf '%s %s\n' "$failures" "$alerted" > "$STATE_FILE"
