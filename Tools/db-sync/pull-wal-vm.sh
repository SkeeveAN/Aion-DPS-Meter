#!/usr/bin/env bash
# Holt den Litestream-Mitschnitt (WAL) vom Server aiondps.com auf das Unraid (alle 5 Minuten per Cron, nur Aenderungen) und ueberwacht die Kette.
# Der Schluessel ~/.ssh/dpsmeter_wal darf auf dem Server nur diesen einen Ordner lesen (rrsync -ro). Kein --delete: eine
# geloeschte oder kaputte Quelle darf die Kopie hier nicht mitreissen. Aufgeraeumt wird nach Alter (die Quelle behaelt 10 Tage, hier 12; Stufe 0 nur 1 Tag).
#
# Ueberwachung: ~/dpsmeter-db/status/ALARM existiert, solange etwas nicht stimmt (der Daily-Doing-Check auf dem PC zeigt sie beim Sitzungsstart):
#   - 3 Abholungen in Folge fehlgeschlagen (= 15 Minuten)
#   - die neueste Mitschnitt-Datei ist aelter als 30 Minuten (der Dienst auf dem Server steht)
#   - der letzte gelungene Bau der fertigen Dateien (build-aktuell.sh) ist aelter als 3 Stunden
#   - die monatliche Gegenpruefung gegen den Server (pull-db.sh) fand Abweichungen
set -u
NAS=/var/www/backups/aiondps/wal
SERVER=root@89.22.107.203
STATUS=$HOME/dpsmeter-db/status
RS="ssh -4 -i $HOME/.ssh/dpsmeter_wal -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=30 -o ServerAliveCountMax=4"
mkdir -p "$STATUS"
exec 8>/tmp/pull-wal-script.lock
flock -w 300 8 || { echo "$(date -Is) pull-wal laeuft schon (Sperre)" >&2; exit 0; }
log() { echo "$(date -Is) $*"; }
fail=0

if ! mountpoint -q /var/www; then
  log "FEHLER: Unraid nicht eingehaengt" >&2; fail=1
elif ! rsync -e "$RS" --list-only "$SERVER:haupt/" > /dev/null 2>&1; then
  log "FEHLER: Server oder Mitschnitt nicht erreichbar" >&2; fail=1
else
  mkdir -p "$NAS/haupt" "$NAS/archiv"
  for d in haupt archiv; do
    rsync -e "$RS" -rt --partial-dir=.rsync-partial --exclude='*.tmp' "$SERVER:$d/" "$NAS/$d/"
    rc=$?
    # 24 = Datei war beim Start der Uebertragung schon weg (der Server raeumt auf): normal
    if [ "$rc" -ne 0 ] && [ "$rc" -ne 24 ]; then log "FEHLER: rsync $d Code $rc" >&2; fail=1; fi
  done
  # Stufe 0 (viele kleine Dateien) ist nach kurzer Zeit in Stufe 1 zusammengefasst (die Quelle loescht sie nach Minuten): hier nur 1 Tag behalten.
  find "$NAS" -path "*/ltx/0/*" -type f -mtime +1 -delete
  find "$NAS" -type f -mtime +12 -delete
  find "$NAS" -type f -name '*.tmp' -mmin +30 -delete
  find "$NAS" -mindepth 2 -type d -empty -not -path '*/ltx*' -delete 2>/dev/null
fi

if [ "$fail" = 0 ]; then
  echo 0 > "$STATUS/wal.fails"; date +%s > "$STATUS/wal.lastok"
else
  echo $(( $(cat "$STATUS/wal.fails" 2>/dev/null || echo 0) + 1 )) > "$STATUS/wal.fails"
fi

# --- Alarm ---
now=$(date +%s); problems=()
[ "$(cat "$STATUS/wal.fails" 2>/dev/null || echo 0)" -ge 3 ] && problems+=("Abholung vom Server $(cat "$STATUS/wal.fails") Mal in Folge fehlgeschlagen")
newest=$(find "$NAS/haupt/ltx" -type f -not -name '*.tmp' -printf '%T@\n' 2>/dev/null | sort -n | tail -1 | cut -d. -f1)
if [ -n "${newest:-}" ] && [ $((now - newest)) -gt 1800 ]; then problems+=("neueste Mitschnitt-Datei ist $(( (now - newest) / 60 )) Minuten alt")
elif [ -z "${newest:-}" ] && [ "$fail" = 0 ]; then problems+=("keine Mitschnitt-Dateien vorhanden"); fi
b=$(cat "$STATUS/build.lastok" 2>/dev/null || echo 0)
[ $((now - b)) -gt 10800 ] && problems+=("fertige Datenbank wurde seit $(( (now - b) / 3600 )) Stunden nicht gebaut")
[ -f "$STATUS/crosscheck.alarm" ] && problems+=("$(cat "$STATUS/crosscheck.alarm")")
if [ "${#problems[@]}" -gt 0 ]; then
  { echo "Stand $(date -Is):"; printf ' - %s\n' "${problems[@]}"; } > "$STATUS/ALARM"
  log "ALARM: ${problems[*]}" >&2
else
  rm -f "$STATUS/ALARM"
fi
# --- Push (ntfy, same topic and login as the external watchdog) ---
# One message when the alarm appears or its wording changes (numbers such as the minutes are ignored), a reminder every 6 hours, and one OK message when it is gone.
NTFY_URL=https://ntfy.local.skeeve.tv/aionDPS; NTFY_PASS_FILE=/home/skeeve/aiondps-watchdog/ntfy-pass
push_alarm() { [ -r "$NTFY_PASS_FILE" ] && curl -s -o /dev/null -m 15 -u "wachter:$(cat "$NTFY_PASS_FILE")" -H "Title: $1" -H "Priority: $3" -H "Tags: $4" -d "$2" "$NTFY_URL" || true; }
if [ "${#problems[@]}" -gt 0 ]; then
  body=$(printf '%s; ' "${problems[@]}"); sig=$(printf '%s' "$body" | tr -d '0-9' | md5sum | cut -d' ' -f1)
  lastsig=$(cat "$STATUS/ALARM.push" 2>/dev/null || true); lastat=$(stat -c %Y "$STATUS/ALARM.push" 2>/dev/null || echo 0)
  if [ "$sig" != "$lastsig" ] || [ $((now - lastat)) -gt 21600 ]; then
    push_alarm "AionDPS Datenbank-Sicherung (VM)" "$body" high floppy_disk,warning
    echo "$sig" > "$STATUS/ALARM.push"
  fi
elif [ -f "$STATUS/ALARM.push" ]; then
  push_alarm "AionDPS Datenbank-Sicherung (VM): wieder in Ordnung" "Der Alarm der Sicherung ist weg." default white_check_mark
  rm -f "$STATUS/ALARM.push"
fi
[ "$fail" = 0 ] && log "ok $(du -sh "$NAS" | cut -f1)"
exit "$fail"
