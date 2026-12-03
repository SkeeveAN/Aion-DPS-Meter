#!/usr/bin/env bash
# Nightly copy of the live database (aiondps.com) on the always-on VM "debian" in the home network (cron 3:50, see below).
# It runs there instead of on the PC, so the server is asked once a day, and the PC takes its copy from the VM (Tools/db-sync/pull-from-vm.sh).
#
#   ~/dpsmeter-db/dpsmeter.sqlite                          the current copy of the main file
#   ~/dpsmeter-db/backups/dpsmeter-YYYY-MM-DD.sqlite.gz    only the newest 2 days stay on the VM (24 GB disk), as a quick fallback
#
# The long-term copies go to the Unraid share that the VM mounts at /var/www (it has terabytes of space), outside every web root:
#   /var/www/backups/aiondps/haupt/taeglich/    dpsmeter-YYYY-MM-DD.sqlite.gz     daily, the newest 14 are kept
#   /var/www/backups/aiondps/haupt/monatlich/   dpsmeter-YYYY-MM.sqlite.gz        the copy of the 1st of each month, the newest 12 are kept
#   /var/www/backups/aiondps/archiv/            uploads-archive-YYYY-MM-DD.sqlite the raw payload file, the newest 7 are kept
#   /var/www/backups/aiondps/LIESMICH.txt       what is where
#   ~/dpsmeter-db/uploads-archive.sqlite                   the second file with the gzipped raw payloads; the one before it as .prev
#
# The key ~/.ssh/dpsmeter_pull may only run /usr/local/sbin/dpsmeter-dbpull on the server (forced command, from= the home IP): the request word
# "main" or "archive" makes the server stream a consistent sqlite .backup of that file to stdout. The server has about 200 disk operations per
# second, so nothing else is read there (no integrity check on its side; it is done here on the copy).
#
# crontab of the user skeeve on the VM:
#   50 3 * * * flock -n /tmp/pull-db.lock $HOME/dpsmeter-db/pull-db.sh >> $HOME/dpsmeter-db/pull-db.log 2>&1
set -euo pipefail
KEEP_DAYS="${KEEP_DAYS:-2}"
NAS=/var/www/backups/aiondps
MIN_FREE_MB="${MIN_FREE_MB:-5000}"
cd "$(dirname "$0")"
mkdir -p backups
day=$(date +%F)
server=root@89.22.107.203
ssh_pull() { ssh -4 -C -i "$HOME/.ssh/dpsmeter_pull" -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=30 "$server" "$1"; }

free_mb=$(df --output=avail -m . | tail -1 | tr -d ' ')
if [ "$free_mb" -lt "$MIN_FREE_MB" ]; then
  echo "$(date -Is) only ${free_mb} MB free, less than ${MIN_FREE_MB}: not pulling" >&2
  exit 1
fi

tmp=$(mktemp ./pull-XXXXXX.sqlite)
tmp_archive=$(mktemp ./pull-archive-XXXXXX.sqlite)
trap 'rm -f "$tmp" "$tmp_archive"' EXIT

ssh_pull main > "$tmp"
[ "$(head -c 15 "$tmp")" = "SQLite format 3" ] && [ "$(stat -c %s "$tmp")" -gt 1000000 ]
[ "$(sqlite3 "$tmp" 'pragma quick_check')" = "ok" ]
gzip -c "$tmp" > "backups/dpsmeter-$day.sqlite.gz"
mv "$tmp" dpsmeter.sqlite
ls -1t backups/dpsmeter-*.sqlite.gz | tail -n +$((KEEP_DAYS + 1)) | xargs -r rm --
nas_ok=0
if mountpoint -q /var/www && mkdir -p "$NAS/haupt/taeglich" "$NAS/haupt/monatlich" "$NAS/archiv" && chmod 700 "$NAS" 2>/dev/null; then nas_ok=1; else echo "$(date -Is) the Unraid share is not available, only the local copy is kept" >&2; fi
if [ "$nas_ok" = 1 ]; then
  cp "backups/dpsmeter-$day.sqlite.gz" "$NAS/haupt/taeglich/.new-$day" && mv "$NAS/haupt/taeglich/.new-$day" "$NAS/haupt/taeglich/dpsmeter-$day.sqlite.gz"
  ls -1t "$NAS"/haupt/taeglich/dpsmeter-*.sqlite.gz | tail -n +15 | xargs -r rm --
  if [ "$(date +%d)" = "01" ]; then
    cp "backups/dpsmeter-$day.sqlite.gz" "$NAS/haupt/monatlich/.new-$day" && mv "$NAS/haupt/monatlich/.new-$day" "$NAS/haupt/monatlich/dpsmeter-$(date +%Y-%m).sqlite.gz"
    ls -1t "$NAS"/haupt/monatlich/dpsmeter-*.sqlite.gz | tail -n +13 | xargs -r rm --
  fi
fi
echo "$(date -Is) main $(du -h dpsmeter.sqlite | cut -f1) pulled, $(ls backups | wc -l) daily copies kept"

# The archive only grows: a copy clearly smaller than the one we have is a cut off transfer and is not taken over.
ssh_pull archive > "$tmp_archive"
[ "$(head -c 15 "$tmp_archive")" = "SQLite format 3" ]
[ "$(sqlite3 "$tmp_archive" 'pragma quick_check')" = "ok" ]
new_size=$(stat -c %s "$tmp_archive")
old_size=$(stat -c %s uploads-archive.sqlite 2>/dev/null || echo 0)
if [ "$new_size" -lt $((old_size / 10 * 9)) ]; then
  echo "$(date -Is) archive copy is smaller than the one we have ($new_size < $old_size bytes), not taken over" >&2
  exit 1
fi
[ -f uploads-archive.sqlite ] && mv -f uploads-archive.sqlite uploads-archive.sqlite.prev
if [ "$nas_ok" = 1 ]; then
  cp "$tmp_archive" "$NAS/archiv/.new-$day" && mv "$NAS/archiv/.new-$day" "$NAS/archiv/uploads-archive-$day.sqlite"
  ls -1t "$NAS"/archiv/uploads-archive-*.sqlite | tail -n +8 | xargs -r rm --
fi
mv "$tmp_archive" uploads-archive.sqlite
echo "$(date -Is) archive $(du -h uploads-archive.sqlite | cut -f1) pulled"
