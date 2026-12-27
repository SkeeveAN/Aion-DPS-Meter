# Server-Alarme: Installation

Auf dem Server (ssh alfahosting) installiert seit 23.12.2026.

`fail2ban` (seit 27.12.2026, alle 10 Minuten) meldet per Mail, wenn ein Anschluss gesperrt ist, der heute oder gestern Kaempfe hochgeladen hat.
Der Empfaenger steht als `MAIL_TO=` in /etc/aiondps-alarm/ntfy.env (nicht im Repo). Test ohne Mail: `ALARM_DRY=1 aiondps-alarm fail2ban`.

## 1. Zugang fuer ntfy (kein neuer Zugang)
Der Server braucht dieselben Werte wie der externe Watchdog auf der VM (Nutzer `wachter`, nur Schreibrecht auf das Thema `aionDPS`).
Das Passwort steht auf der VM in ~/aiondps-watchdog/ntfy-pass. Auf dem Server:

    install -d -m 0700 /etc/aiondps-alarm
    install -m 0600 /dev/null /etc/aiondps-alarm/ntfy.env
    printf 'NTFY_URL=https://ntfy.local.skeeve.tv\nNTFY_TOPIC=aionDPS\nNTFY_USER=wachter\nNTFY_PASS=<Passwort der VM>\n' > /etc/aiondps-alarm/ntfy.env

(Der Server erreicht ntfy.local.skeeve.tv von aussen, geprueft: /v1/health liefert 200.)
Wer das Passwort nicht auf den Hoster legen will: eigenen Nutzer "server" mit Schreibrecht auf dasselbe Thema auf der VM anlegen (`ntfy user add`, `ntfy access server aionDPS write-only`) - das waere der einzige neue Zugang.

## 2. Skript und Timer
    install -m 0755 aiondps-alarm /usr/local/sbin/aiondps-alarm
    install -m 0644 aiondps-alarm@.service aiondps-alarm-cert.timer aiondps-alarm-disk.timer aiondps-alarm-litestream.timer aiondps-alarm-fail2ban.timer /etc/systemd/system/
    systemctl daemon-reload
    # Trockenlauf (sendet nichts, zeigt nur, was gemeldet wuerde):
    ALARM_DRY=1 /usr/local/sbin/aiondps-alarm cert; ALARM_DRY=1 /usr/local/sbin/aiondps-alarm disk; ALARM_DRY=1 /usr/local/sbin/aiondps-alarm litestream
    # Echter Test einer Meldung: CERT_WARN_DAYS=400 /usr/local/sbin/aiondps-alarm cert   (alle Zertifikate laufen "bald" ab -> eine Push; Entwarnung mit dem normalen Lauf)
    systemctl enable --now aiondps-alarm-cert.timer aiondps-alarm-disk.timer aiondps-alarm-litestream.timer aiondps-alarm-fail2ban.timer

Altlasten, die nicht erneuert werden (z. B. mail.mengel-web.de-0001, www.mengel-web.de-0001), per
`Environment=CERT_IGNORE="mail.mengel-web.de-0001 www.mengel-web.de-0001"` in einem Drop-in (`systemctl edit aiondps-alarm@cert.service`) ausnehmen, falls sie je ablaufen.
Schwellen (Standard in Klammern): CERT_WARN_DAYS (14), DISK_WARN_PCT (80), LS_MAX_AGE_MIN (15).

## 3. Rueckweg
    systemctl disable --now aiondps-alarm-cert.timer aiondps-alarm-disk.timer aiondps-alarm-litestream.timer aiondps-alarm-fail2ban.timer
    rm /usr/local/sbin/aiondps-alarm /etc/systemd/system/aiondps-alarm*; rm -r /var/lib/aiondps-alarm /etc/aiondps-alarm

## 4. flock und Rollback im Deploy
Die Patches (`flock-und-rollback-*.diff`, fertige Dateien in patch-ziel/fertige-dateien/) gehoeren ins Repo (Backend/deploy). Wichtig:
`dpsmeter_install` liegt als KOPIE in /usr/local/bin und muss nach dem Merge einmal neu dorthin kopiert werden
(`install -m 0755 Backend/deploy/dpsmeter_install /usr/local/bin/dpsmeter_install`); install-backend.sh kommt wie immer per git.
Umgebung: DPSMETER_ROLLBACK=0 schaltet den Rollback ab (nur pruefen), DPSMETER_HEALTH_WAIT_S (180) die Wartezeit.
