#!/usr/bin/env bash
# "Sofort": holt den Mitschnitt noch einmal vom Server (nur Neues, wenige Sekunden) und baut danach die fertigen Dateien. Dauert etwa 5-6 Minuten.
# Aufruf vom PC: Tools/db-sync/pull-from-vm.sh --jetzt
set -u
cd "$HOME/dpsmeter-db"
./pull-wal.sh
./build-aktuell.sh
