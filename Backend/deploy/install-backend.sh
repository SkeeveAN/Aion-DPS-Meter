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
  # Already in the file cache (>= 95 % resident, e.g. a second deploy shortly after the first)? Then the slow read is skipped.
  if [[ -f "$f" ]] && command -v fincore >/dev/null 2>&1; then
    read -r res size < <(fincore -b -n -o RES,SIZE "$f" 2>/dev/null) || true
    if [[ -n "${size:-}" && "$size" -gt 0 && $((res * 100 / size)) -ge 95 ]]; then
      echo "    $(basename "$f") liegt schon im Cache ($((res * 100 / size)) %), wird nicht gelesen."
      continue
    fi
  fi
  # idle I/O class and lowest CPU priority: the old backend keeps the disk for its own requests (a plain dd took all of it, the site answered 502 for minutes)
  [[ -f "$f" ]] && ionice -c3 nice -n 19 dd if="$f" of=/dev/null bs=4M status=none || true
done

echo "==> Starte Service neu..."
systemctl restart "$SERVICE_NAME"
sleep 2
systemctl status "$SERVICE_NAME" --no-pager -l | head -12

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
