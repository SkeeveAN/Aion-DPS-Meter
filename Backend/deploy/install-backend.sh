#!/usr/bin/env bash
# Installiert die Backend-Abhängigkeiten, wendet ausstehende DB-Migrationen an
# und startet den systemd-Service (neu). Beliebig oft wiederholbar - jeder
# Schritt ist idempotent.
#
# Wird ausschließlich vom Bootstrap-Skript `dpsmeter_install` aufgerufen,
# NACHDEM der Git-Checkout bereits aktualisiert wurde - dieses Skript rührt
# absichtlich nicht selbst an git, damit es sich nicht während der eigenen
# Ausführung unter sich selbst verändert (siehe dpsmeter_install).
set -euo pipefail

REPO_DIR="/opt/dpsmeter"
SERVICE_NAME="aion-dpsmeter-backend"
SERVICE_USER="aion-dpsmeter"

if [[ "$EUID" -ne 0 ]]; then
  echo "install-backend.sh muss als root laufen (braucht systemctl + die Service-Unit-Datei)." >&2
  exit 1
fi

# Direct call without dpsmeter_install: take the deploy lock here (dpsmeter_install already holds it and passes the descriptor on).
if [[ -z "${DPSMETER_DEPLOY_LOCKED:-}" ]]; then
  mkdir -p /run/lock
  exec 9>/run/lock/dpsmeter-deploy.lock
  flock -n 9 || { echo "Ein anderes Deploy laeuft gerade, breche ab." >&2; exit 1; }
fi

# Health check after the restart: /api/stats/summary must answer 200 (the same query the watchdog uses). Tunable through the environment.
HEALTH_URL="${DPSMETER_HEALTH_URL:-http://127.0.0.1:4000/api/stats/summary}"
HEALTH_WAIT_S="${DPSMETER_HEALTH_WAIT_S:-180}"
ROLLBACK="${DPSMETER_ROLLBACK:-1}"   # 0 = only check and report, never go back
PREV_COMMIT="${DPSMETER_PREV_COMMIT:-}"

wait_healthy() { # waits up to HEALTH_WAIT_S seconds for HTTP 200
  local end=$((SECONDS + HEALTH_WAIT_S)) code
  while (( SECONDS < end )); do
    code=$(curl -s -o /dev/null -m 15 -w '%{http_code}' "$HEALTH_URL" || true)
    [[ "$code" == 200 ]] && return 0
    sleep 3
  done
  return 1
}

# Going back is only safe when the new version added no migration that old code cannot live with (DROP/RENAME/NOT NULL without default).
# Migrations only ever move forward; old code on a database with additional tables/columns runs fine, on a removed column it does not.
rollback_is_safe() {
  local new_head files
  new_head=$(git -C "$REPO_DIR" rev-parse HEAD)
  files=$(git -C "$REPO_DIR" diff --name-only --diff-filter=A "$PREV_COMMIT" "$new_head" -- Backend/drizzle | grep '\.sql$' || true)
  [[ -z "$files" ]] && return 0
  while IFS= read -r f; do
    if git -C "$REPO_DIR" show "$new_head:$f" | grep -Eqi '\b(DROP|RENAME)\b'; then
      echo "Migration $f enthaelt DROP/RENAME: kein automatischer Rollback moeglich." >&2
      return 1
    fi
  done <<< "$files"
  return 0
}

echo "==> Installiere Backend-Abhängigkeiten..."
su - "$SERVICE_USER" -s /bin/bash -c "
  set -e
  cd '$REPO_DIR/Backend'
  corepack enable >/dev/null 2>&1 || true
  pnpm install
  if [[ ! -f .env ]]; then
    cp .env.example .env
  fi
  pnpm run db:migrate
  pnpm run db:seed
  pnpm run content:sync
"

echo "==> Installiere/aktualisiere systemd-Unit..."
cp "$REPO_DIR/Backend/deploy/aion-dpsmeter-backend.service" "/etc/systemd/system/$SERVICE_NAME.service"
# Reads the database file once in big blocks before the start (a cold start in 4 KB pieces took a quarter of an hour at 200 IOPS).
mkdir -p "/etc/systemd/system/$SERVICE_NAME.service.d"
install -m 0644 "$REPO_DIR/Backend/deploy/aion-dpsmeter-backend.prewarm.conf" "/etc/systemd/system/$SERVICE_NAME.service.d/prewarm.conf"
systemctl daemon-reload
systemctl enable "$SERVICE_NAME" >/dev/null

# VACUUM laeuft nicht im Deploy (hielt die Seite ~8 Minuten offline), sondern sonntags nachts per Cron, und das Skript tut nur etwas bei vielen freien Seiten.
install -m 0755 "$REPO_DIR/Backend/deploy/dpsmeter-vacuum" /usr/local/sbin/dpsmeter-vacuum
echo '40 4 * * 0 root /usr/local/sbin/dpsmeter-vacuum >> /var/log/dpsmeter-vacuum.log 2>&1' > /etc/cron.d/dpsmeter-vacuum

install -m 0755 "$REPO_DIR/Backend/deploy/dpsmeter_keys" /usr/local/bin/dpsmeter_keys

# Size limit of the journal (the disk operations of this server are scarce); journald is only restarted when the file changed.
mkdir -p /etc/systemd/journald.conf.d
if ! cmp -s "$REPO_DIR/Backend/deploy/journald-aiondps.conf" /etc/systemd/journald.conf.d/aiondps.conf; then
  install -m 0644 "$REPO_DIR/Backend/deploy/journald-aiondps.conf" /etc/systemd/journald.conf.d/aiondps.conf
  systemctl restart systemd-journald || true
fi

# Read the database into the file cache while the OLD backend still answers: the restart then finds it there and the pause is a few seconds,
# not the 5-8 minutes a cold read of the 2.4 GB file takes at 200 IOPS (all API calls got a 502 meanwhile). A failed read must not stop the deploy.
echo "==> Lese die Datenbank vor (das alte Backend laeuft weiter)..."
DB_FILE="$REPO_DIR/Backend/data/dpsmeter.sqlite"
for f in "$DB_FILE" "$DB_FILE-wal"; do
  # No skip when the file is "mostly" cached: the missing few percent are scattered pages that would be read one by one at 200 IOPS during the restart (5 minutes of downtime on
  # 2026-12-09 with 97 % cached). Read here with idle I/O priority while the old backend answers; the cached part costs seconds.
  # idle I/O class and lowest CPU priority: the old backend keeps the disk for its own requests (a plain dd took all of it, the site answered 502 for minutes)
  [[ -f "$f" ]] && ionice -c3 nice -n 19 dd if="$f" of=/dev/null bs=4M status=none || true
done

# Read the code of the new version into the file cache the same way (build the server once, start nothing): the restart then does not wait for the disk.
echo "==> Lade den Code vor (das alte Backend laeuft weiter)..."
su - "$SERVICE_USER" -s /bin/bash -c "cd '$REPO_DIR/Backend' && ionice -c3 nice -n 19 ./node_modules/.bin/tsx src/warmup.ts" >/dev/null 2>&1 || true

echo "==> Starte Service neu..."
systemctl restart "$SERVICE_NAME"
sleep 2
systemctl status "$SERVICE_NAME" --no-pager -l | head -12

echo "==> Pruefe, ob das neue Backend antwortet (bis zu ${HEALTH_WAIT_S} s)..."
if wait_healthy; then
  echo "==> Backend antwortet."
else
  echo "FEHLER: $HEALTH_URL antwortet nach dem Neustart nicht mit 200." >&2
  journalctl -u "$SERVICE_NAME" -n 30 --no-pager >&2 || true
  if [[ "$ROLLBACK" == 1 && -n "$PREV_COMMIT" ]] && rollback_is_safe; then
    echo "==> Gehe auf den vorigen Stand $PREV_COMMIT zurueck..." >&2
    su - "$SERVICE_USER" -s /bin/bash -c "
      set -e
      cd '$REPO_DIR'
      git reset --hard '$PREV_COMMIT'
      cd Backend
      pnpm install --frozen-lockfile
    "
    systemctl restart "$SERVICE_NAME"
    if wait_healthy; then
      echo "ROLLBACK ERFOLGREICH: laeuft wieder auf $PREV_COMMIT. Der neue Stand ist NICHT live; Ursache pruefen, dann erneut deployen." >&2
    else
      echo "ROLLBACK GESCHEITERT: auch der vorige Stand antwortet nicht. Sofort pruefen (journalctl -u $SERVICE_NAME)." >&2
    fi
  else
    echo "Kein Rollback (abgeschaltet, kein vorheriger Stand bekannt oder Migration nicht rueckwaertsfaehig). Handarbeit noetig." >&2
  fi
  exit 1
fi

# nginx keeps public pages for 60 s (see the aiondps cache); after a deploy they should show the new state at once.
# The cache key carries a version ($aiondps_cache_ver): a new version = all old entries are never asked for again and expire on their own.
# (Deleting the cache files made nginx log a [crit] unlink() line for each of them, 300-1800 per deploy.)
if [[ -d /etc/nginx/conf.d ]]; then
  {
    echo "# Rewritten by every deploy (install-backend.sh): a new version means a new cache key, the old entries expire on their own."
    echo "map \"\" \$aiondps_cache_ver { default \"$(date +%s)\"; }"
  } > /etc/nginx/conf.d/aiondps_cache_version.conf
  nginx -t 2>/dev/null && systemctl reload nginx || echo "WARNUNG: nginx-Cache-Version nicht neu geladen"
fi

echo "==> Fertig."
