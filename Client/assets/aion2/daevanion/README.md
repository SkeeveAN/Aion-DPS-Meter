# Aion-2-Daevanion-Bretter

`nodes.json` — Knoten-ID -> `[Brett, Zeile, Spalte, Grad, Typ, Stat-Token bzw. Skill-ID, Wert bzw. Level]`
und Brett-ID -> `[Name, Klasse]`. Nur Fakten, abgeleitet aus der Spieltabelle `DaevanionNode`
des installierten Clients (Patch 2.0.16, Stand 2026-12-18; erzeugt mit `Tools/aion2-icons/build_nodes.py`,
identisch mit der Backend-Datei `daevanion_nodes.json`). Genutzt von
`Aion2DaevanionCatalog`, um die im Login-Paket 0x26e2 gesendeten freigeschalteten Knoten
(Brett + Knoten-IDs) in Boni zu uebersetzen.
