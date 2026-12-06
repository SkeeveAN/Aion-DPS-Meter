#!/bin/bash
# Runs on the always-on VM "debian" (home network) every minute, checks aiondps.com FROM OUTSIDE and pushes an alarm to the phone via the own ntfy server
# (ntfy.local.skeeve.tv, runs on this VM behind the Nginx Proxy Manager on the Unraid; login "wachter", write-only on the topic)
# (works even when the whole alfahosting server and its mail system are down). 2 failed minutes in a row -> alarm, then one OK message with the duration.
# The ntfy password lives only in ~/aiondps-watchdog/ntfy-pass on the VM, never in the repo. Messages carry no personal data.
set -u
DIR="$HOME/aiondps-watchdog"; mkdir -p "$DIR"
TOPIC=aionDPS; NTFY=https://ntfy.local.skeeve.tv; NTFY_PASS=$(cat "$DIR/ntfy-pass")
LIMIT_S=20; FAILS_FOR_ALARM=2

# Control: when the home internet itself is down, nothing is judged (no false alarm, and no push could be sent anyway).
curl -fs -o /dev/null -m 10 "$NTFY/v1/health" || exit 0
curl -fs -o /dev/null -m 10 https://www.cloudflare.com/cdn-cgi/trace || exit 0

push() { # title message priority tags
  curl -s -o /dev/null -m 15 -u "wachter:$NTFY_PASS" -H "Title: $1" -H "Priority: $3" -H "Tags: $4" -d "$2" "$NTFY/$TOPIC"
}

problem=""
out=$(curl -s -o /dev/null -m "$LIMIT_S" -w "%{http_code} %{time_total}" https://aiondps.com/api/servers); code=${out%% *}
[[ "$code" == 200 ]] || problem="aiondps.com: HTTP-Status $code nach ${out##* } s"
[[ "${WATCHDOG_TEST:-}" == fail ]] && problem="TEST: simulierter Ausfall"

fails=$(cat "$DIR/fails" 2>/dev/null || echo 0)
if [[ -n "$problem" ]]; then
  fails=$((fails+1)); echo "$fails" > "$DIR/fails"
  if [[ ! -f "$DIR/down_since" && $fails -ge $FAILS_FOR_ALARM ]]; then
    date +%s > "$DIR/down_since"
    push "aiondps.com ist NICHT erreichbar" "Der Check von außen schlägt seit etwa $fails Minuten fehl (Uhrzeit $(date +%H:%M)). $problem" urgent rotating_light
  fi
else
  if [[ -f "$DIR/down_since" ]]; then
    start=$(cat "$DIR/down_since"); mins=$(( ($(date +%s)-start)/60 + 1 ))
    push "aiondps.com ist wieder erreichbar" "Antwortet wieder seit $(date +%H:%M) Uhr. Ausfall seit $(date -d @"$start" +%H:%M) Uhr, etwa $mins Minuten." default white_check_mark
    rm -f "$DIR/down_since"
  fi
  echo 0 > "$DIR/fails"
fi
exit 0
