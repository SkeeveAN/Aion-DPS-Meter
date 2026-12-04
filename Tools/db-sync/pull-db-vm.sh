#!/usr/bin/env bash
# Naechtliche Tageskopie der Datenbanken auf der immer laufenden VM "debian" (Cron 3:50). Seit 4.12.2026 liest sie NICHTS mehr vom Server:
# sie holt den Mitschnitt noch einmal (pull-wal.sh), baut daraus die fertigen Dateien (build-aktuell.sh) und legt die Tageskopien ab.
# Faellt der Bau aus, wird wie frueher direkt vom Server geholt (VACUUM INTO ueber den Schluessel ~/.ssh/dpsmeter_pull, Zwangsbefehl dpsmeter-dbpull).
# Am 1. jedes Monats wird zusaetzlich einmal direkt vom Server geholt und mit dem Bau aus dem Mitschnitt verglichen (Gegenpruefung).
#
#   Unraid /var/www/backups/aiondps/aktuell/       die fertigen, aktuellen Dateien (stuendlich neu, PC holt sie ueber die Verweise unten)
#   ~/dpsmeter-db/dpsmeter.sqlite, uploads-archive.sqlite   Verweise (Symlinks) auf diese beiden Dateien
#   ~/dpsmeter-db/backups/dpsmeter-JJJJ-MM-TT.sqlite.gz     nur die neuesten 2 Tage bleiben auf der VM (Platte 24 GB)
#   Unraid .../haupt/taeglich     dpsmeter-JJJJ-MM-TT.sqlite.gz   taeglich, die neuesten 14
#   Unraid .../haupt/monatlich    dpsmeter-JJJJ-MM.sqlite.gz      Kopie vom 1., die neuesten 12
#   Unraid .../archiv             uploads-archive-JJJJ-MM-TT.sqlite   die neuesten 7
#
# crontab des Benutzers skeeve auf der VM:
#   50 3 * * * flock -n /tmp/pull-db.lock $HOME/dpsmeter-db/pull-db.sh >> $HOME/dpsmeter-db/pull-db.log 2>&1
set -euo pipefail
KEEP_DAYS="${KEEP_DAYS:-2}"
MIN_FREE_MB="${MIN_FREE_MB:-3000}"
NAS=/var/www/backups/aiondps
AK=$NAS/aktuell
STATUS=$HOME/dpsmeter-db/status
cd "$(dirname "$0")"
mkdir -p backups "$STATUS"
day=$(date +%F)
server=root@89.22.107.203
log() { echo "$(date -Is) $*"; }
ssh_pull() { ssh -4 -C -i "$HOME/.ssh/dpsmeter_pull" -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=30 "$server" "$1"; }

free_mb=$(df --output=avail -m . | tail -1 | tr -d ' ')
if [ "$free_mb" -lt "$MIN_FREE_MB" ]; then log "only ${free_mb} MB free, less than ${MIN_FREE_MB}: not copying" >&2; exit 1; fi
mountpoint -q /var/www || { log "the Unraid share is not mounted" >&2; exit 1; }

# 1. Aktuellen Stand aus dem Mitschnitt bauen
./pull-wal.sh >/dev/null 2>&1 || log "pull-wal: Server nicht erreichbar, der Mitschnitt hat den Stand der letzten Abholung" >&2
src=replica
if ! ./build-aktuell.sh; then
  log "Bau aus dem Mitschnitt fehlgeschlagen: FALLBACK, direkt vom Server" >&2
  src=server
  tmp=$(mktemp "$AK/.neu-direkt-XXXXXX"); tmp_a=$(mktemp "$AK/.neu-direkt-archiv-XXXXXX")
  trap 'rm -f "$tmp" "$tmp_a"' EXIT
  ssh_pull main > "$tmp"
  [ "$(head -c 15 "$tmp")" = "SQLite format 3" ] && [ "$(sqlite3 "$tmp" 'pragma quick_check')" = "ok" ]
  ssh_pull archive > "$tmp_a"
  [ "$(head -c 15 "$tmp_a")" = "SQLite format 3" ] && [ "$(sqlite3 "$tmp_a" 'pragma quick_check')" = "ok" ]
  mv -f "$tmp" "$AK/dpsmeter.sqlite"; mv -f "$tmp_a" "$AK/uploads-archive.sqlite"
  date +%s > "$STATUS/build.lastok"
fi
# Verweise sicherstellen (die alten echten Dateien wurden am 4.12.2026 ersetzt)
for f in dpsmeter.sqlite uploads-archive.sqlite; do
  [ -L "$f" ] && [ "$(readlink "$f")" = "$AK/$f" ] || ln -sfn "$AK/$f" "$f"
done

# 2. Tageskopien
gzip -c "$AK/dpsmeter.sqlite" > "backups/.neu-$day" && mv "backups/.neu-$day" "backups/dpsmeter-$day.sqlite.gz"
ls -1t backups/dpsmeter-*.sqlite.gz | tail -n +$((KEEP_DAYS + 1)) | xargs -r rm --
mkdir -p "$NAS/haupt/taeglich" "$NAS/haupt/monatlich" "$NAS/archiv"
cp "backups/dpsmeter-$day.sqlite.gz" "$NAS/haupt/taeglich/.neu-$day" && mv "$NAS/haupt/taeglich/.neu-$day" "$NAS/haupt/taeglich/dpsmeter-$day.sqlite.gz"
ls -1t "$NAS"/haupt/taeglich/dpsmeter-*.sqlite.gz | tail -n +15 | xargs -r rm --
if [ "$(date +%d)" = "01" ]; then
  cp "backups/dpsmeter-$day.sqlite.gz" "$NAS/haupt/monatlich/.neu-$day" && mv "$NAS/haupt/monatlich/.neu-$day" "$NAS/haupt/monatlich/dpsmeter-$(date +%Y-%m).sqlite.gz"
  ls -1t "$NAS"/haupt/monatlich/dpsmeter-*.sqlite.gz | tail -n +13 | xargs -r rm --
fi
cp "$AK/uploads-archive.sqlite" "$NAS/archiv/.neu-$day" && mv "$NAS/archiv/.neu-$day" "$NAS/archiv/uploads-archive-$day.sqlite"
ls -1t "$NAS"/archiv/uploads-archive-*.sqlite | tail -n +8 | xargs -r rm --
log "daily copy ok (source: $src), $(ls backups | wc -l) copies on the VM, $(ls "$NAS/haupt/taeglich" | wc -l) on the Unraid"

# 3. Gegenpruefung am 1. des Monats: einmal direkt vom Server holen und mit dem Bau aus dem Mitschnitt vergleichen
if [ "$(date +%d)" = "01" ] && [ "$src" = replica ]; then
  chk=$(mktemp "$NAS/aktuell/.neu-pruef-XXXXXX"); trap 'rm -f "$chk"' EXIT
  if ssh_pull main > "$chk" && [ "$(head -c 15 "$chk")" = "SQLite format 3" ]; then
    diffs=""
    for t in players encounters uploads; do
      a=$(sqlite3 -readonly "$AK/dpsmeter.sqlite" "select count(*) from $t"); b=$(sqlite3 -readonly "$chk" "select count(*) from $t")
      d=$(( b > a ? b - a : a - b )); tol=$(( b / 500 + 50 ))
      log "Gegenpruefung $t: Mitschnitt $a, Server $b"
      [ "$d" -gt "$tol" ] && diffs="$diffs $t($a/$b)"
    done
    if [ -n "$diffs" ]; then echo "Gegenpruefung ${day}: Mitschnitt und Server weichen ab:$diffs" > "$STATUS/crosscheck.alarm"; else rm -f "$STATUS/crosscheck.alarm"; fi
  else
    log "Gegenpruefung: Abruf vom Server fehlgeschlagen" >&2
  fi
fi
