# nginx-Checkliste für aiondps.com

Die nginx-Konfiguration liegt **nicht** im Repo, sondern direkt auf dem Server (`alfahosting`):
`aiondps.com:443` proxied auf das Backend unter `127.0.0.1:4000`. Die folgenden Punkte
gehören dort hin, damit die SEO-Arbeit im Backend (echte Pfad-URLs, Shells, Sitemap) auch bei
Google ankommt. Nach jeder Änderung mit `nginx -t` prüfen und mit `curl -I` nachweisen.

## Redirects / Canonical Host

- Kanonischer Host ist `https://aiondps.com` (ohne `www`). `http://` → `https://` und
  `www.aiondps.com` → `aiondps.com` jeweils per **301**.
- HSTS (in `includes/headers.conf` und `headers_with_index.conf`): `add_header Strict-Transport-Security "max-age=31536000; includeSubDomains; preload" always;`
  Die Zeile `add_header Feature-Policy ...` gibt es nicht mehr (ungültiger Header, nur `Permissions-Policy` bleibt).
- Prüfen: `curl -I http://aiondps.com/`, `curl -I https://www.aiondps.com/` → jeweils `301`
  mit `Location: https://aiondps.com/...`.

## Zwei Ports (Annahme-Thread)

- Das Backend läuft als ein Prozess mit zwei Servern: Port 4000 (Seiten, Lesen) und Port 4001 (Annahme-Thread: Uploads, NC-Teil,
  alles was schreibt). `deploy/aiondps_ingest.conf` gehört nach `/etc/nginx/conf.d/`; sie wählt per `map` den Upstream
  (`$aiondps_api_upstream`), und `location ^~ /api/`, `location /api/feedback` und `= /download/latest` nutzen
  `proxy_pass http://$aiondps_api_upstream;` bzw. `http://aiondps_ingest;`.
- Der Upstream `aiondps_ingest` hat Port 4000 als `backup`: fällt der Thread aus, antwortet nginx mit dem Hauptport.
  Header `x-ingest-thread: 1` zeigt, dass der Annahme-Thread geantwortet hat (`x-read-thread: 1` für die Lese-Threads).
- Abschalten: `INGEST_THREAD=0` in der `.env` (alles wieder im Hauptprozess), nginx muss dafür nicht geändert werden.

## Proxy

- `proxy_set_header Host $host;`, `X-Forwarded-Proto $scheme`, `X-Forwarded-For` - das Backend
  liest davon nichts für Canonical-URLs (die kommen aus `BASE_URL`), aber Logs und Rate-Limit
  brauchen die echte Client-IP.
- `proxy_intercept_errors off;` - das Backend liefert bei unbekannten Pfaden selbst eine 404-Seite
  mit `noindex`; nginx darf die nicht durch eine eigene Fehlerseite ersetzen.

## Wartungsseite

- Fällt das Backend aus (nginx erzeugt 502/503/504), liefert `location /` per `error_page ... =503 @aiondps_maintenance`
  eine statische Wartungsseite in der Browsersprache (Map `$aiondps_maint_lang`, 10 Sprachen, Fallback Englisch),
  mit `Retry-After`, `no-store` und `noindex`. `/api/` bleibt beim schlichten Fehler, damit der Client wiederholt.
- Die Seiten erzeugt `Backend/deploy/maintenance/build.mjs <Zielordner>`; sie liegen auf dem Server unter
  `/var/www/aiondps-maintenance/` (CSS/Logo unter `/_maintenance/`). Texte ändern → Skript laufen lassen, hochladen.
- Kein Schalter nötig: nginx probiert jede Anfrage neu, sobald das Backend wieder antwortet, geht es normal weiter.

## Kompression / Caching

- `gzip on; gzip_types text/html text/css application/javascript application/json application/xml;`
- Cache-Header setzt das Backend selbst (`no-cache` für HTML-Shells, JS/CSS mit `?v=<Hash>` als
  `public, max-age=31536000, immutable`, Bilder `max-age=604800`, `max-age=600` für `sitemap.xml`) - nichts überschreiben.

## Backend-`.env` auf dem Server

- `BASE_URL=https://aiondps.com` (Default im Code, explizit setzen schadet nicht).
- `CORS_ORIGIN=https://aiondps.com` statt `*` - der Desktop-Client ist kein Browser und braucht
  kein CORS; das Web-Frontend ist same-origin.

## Nach dem Deploy

1. `curl -s https://aiondps.com/robots.txt` und `curl -s https://aiondps.com/sitemap.xml | head`
2. Google Search Console + Bing Webmaster Tools per **DNS-TXT** verifizieren (überlebt jede
   Shell-Änderung) und `https://aiondps.com/sitemap.xml` einreichen.
3. Rich-Results-Test auf `/download` und einer Boss-Seite; Lighthouse (SEO ≥ 95).
4. Einen Boss-Link in einem Discord-Testkanal posten - Titel/Beschreibung/Bild müssen der Seite
   entsprechen (`og:*`-Tags aus `src/seo/meta.ts`).
