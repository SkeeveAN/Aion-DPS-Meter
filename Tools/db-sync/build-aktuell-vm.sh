#!/usr/bin/env bash
# Baut auf der VM "debian" aus dem Litestream-Mitschnitt (Unraid) die fertigen, aktuellen Datenbankdateien. Der Server wird dabei NICHT angefragt:
# alles liest nur den Mitschnitt, den pull-wal.sh alle 5 Minuten vom Server geholt hat.
#   /var/www/backups/aiondps/aktuell/dpsmeter.sqlite        Hauptdatenbank (zusammengepackt, ohne freie Seiten)
#   /var/www/backups/aiondps/aktuell/uploads-archive.sqlite das Archiv mit den Roh-Uploads
# ~/dpsmeter-db/dpsmeter.sqlite und ~/dpsmeter-db/uploads-archive.sqlite sind Verweise (Symlinks) auf diese beiden Dateien; der PC holt sie von dort.
# Cron: stuendlich (10 * * * *); sofort per ~/dpsmeter-db/jetzt.sh. Eine neue Datei wird erst nach restore + quick_check per rename gesetzt.
# Status fuer die Ueberwachung: ~/dpsmeter-db/status/build.lastok (Unix-Zeit des letzten gelungenen Laufs).
set -uo pipefail
NAS=/var/www/backups/aiondps
AK=$NAS/aktuell
WAL=$NAS/wal
LS=$HOME/bin/litestream
STATUS=$HOME/dpsmeter-db/status
mkdir -p "$STATUS"
exec 9>/tmp/build-aktuell.lock
flock -n 9 || { echo "$(date -Is) build laeuft schon"; exit 0; }
log() { echo "$(date -Is) $*"; }
mountpoint -q /var/www || { log "FEHLER: Unraid nicht eingehaengt"; exit 1; }
mkdir -p "$AK"
cleanup() { rm -f "$AK"/.roh-* "$AK"/.neu-*; }
trap cleanup EXIT
cleanup

# $1 Ordner im Mitschnitt (haupt|archiv), $2 Zieldatei, $3 1 = zusammenpacken (VACUUM INTO), 0 = die wiederhergestellte Datei nehmen
build_one() {
  local rep=$1 out=$2 pack=$3
  local raw="$AK/.roh-$out" tmp="$AK/.neu-$out" start=$(date +%s)
  # Solange restore den Mitschnitt liest, darf pull-wal.sh nichts dazulegen (gleiche Sperre wie dort): restore braucht Minuten fuer die Dateilisten und saehe sonst
  # neue Dateien ohne die davor ("non-contiguous ltx files"). Das Abholen wartet und holt danach alles nach (der Server behaelt 10 Tage).
  exec 8>/tmp/pull-wal-script.lock
  if ! flock -w 900 8; then exec 8>&-; log "FEHLER: restore $rep: Abholen gibt die Sperre nicht frei"; return 1; fi
  "$LS" restore -o "$raw" "file://$WAL/$rep" > /dev/null 2> "$STATUS/restore-$rep.err"
  local rc=$?
  exec 8>&-
  if [ "$rc" -ne 0 ]; then
    log "FEHLER: restore $rep: $(tail -2 "$STATUS/restore-$rep.err" | tr '\n' ' ')"; return 1
  fi
  rm -f "$raw-wal" "$raw-shm"
  if [ "$pack" = 1 ]; then
    sqlite3 "$raw" "VACUUM INTO '$tmp'" || { log "FEHLER: VACUUM INTO $rep"; return 1; }
    rm -f "$raw"
  else
    mv "$raw" "$tmp"
  fi
  [ "$(head -c 15 "$tmp")" = "SQLite format 3" ] || { log "FEHLER: $out keine SQLite-Datei"; return 1; }
  [ "$(sqlite3 -readonly "$tmp" 'pragma quick_check')" = ok ] || { log "FEHLER: quick_check $out"; return 1; }
  local new_size old_size
  new_size=$(stat -c %s "$tmp"); old_size=$(stat -c %s "$AK/$out" 2>/dev/null || echo 0)
  if [ "$new_size" -lt $((old_size / 10 * 9)) ]; then log "FEHLER: $out ist deutlich kleiner als die vorige ($new_size < $old_size)"; return 1; fi
  mv -f "$tmp" "$AK/$out"
  log "$out $(du -h "$AK/$out" | cut -f1) fertig ($(( $(date +%s) - start )) s)"
}

ok=1
build_one haupt dpsmeter.sqlite 1 || ok=0
build_one archiv uploads-archive.sqlite 0 || ok=0
if [ "$ok" = 1 ]; then date +%s > "$STATUS/build.lastok"; else exit 1; fi
