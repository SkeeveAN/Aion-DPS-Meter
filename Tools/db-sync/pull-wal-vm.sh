#!/usr/bin/env bash
# Holt den Litestream-Mitschnitt (WAL) vom Server aiondps.com auf das Unraid (alle 5 Minuten per Cron, nur Aenderungen).
# Der Schluessel ~/.ssh/dpsmeter_wal darf auf dem Server nur diesen einen Ordner lesen (rrsync -ro). Kein --delete: eine
# geloeschte oder kaputte Quelle darf die Kopie hier nicht mitreissen. Aufgeraeumt wird nach Alter (die Quelle behaelt 4 Tage, hier 7).
set -u
NAS=/var/www/backups/aiondps/wal
SERVER=root@89.22.107.203
RS="ssh -4 -i $HOME/.ssh/dpsmeter_wal -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=30"
mountpoint -q /var/www || { echo "$(date -Is) Unraid nicht eingehaengt" >&2; exit 1; }
rsync -e "$RS" --list-only "$SERVER:haupt/" >/dev/null 2>&1 || exit 0   # Mitschnitt laeuft noch nicht
mkdir -p "$NAS/haupt" "$NAS/archiv"
for d in haupt archiv; do
  rsync -e "$RS" -rt --partial-dir=.rsync-partial "$SERVER:$d/" "$NAS/$d/" || echo "$(date -Is) rsync $d Fehler $?" >&2
done
find "$NAS" -type f -mtime +7 -delete
find "$NAS" -mindepth 2 -type d -empty -delete 2>/dev/null
echo "$(date -Is) ok $(du -sh "$NAS" | cut -f1)"
