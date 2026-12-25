# Aion-2-Gegenstandsdaten

`item_info.json` — Gegenstands-ID -> `[englischer Name, Slot, Grad, Tier, Itemlevel]` für alles Tragbare, gebaut mit
`Tools/aion2-dat/build_item_info.py` aus der Tabelle `Item` des installierten Clients (Stand 2026-12-23), nach jedem Patch neu. Teile, die
es im Spiel nicht mehr gibt, bleiben drin (alte Kämpfe nennen sie). Was hier fehlt, lässt der Client beim Lesen der getragenen Ausrüstung weg.
Genutzt von `Aion2ItemCatalog`.

`stone_grades.json` — Gegenstands-ID eines Manasteins -> Farbe seiner kleinsten Stufe (1 weiß, 2 grün), aus `Item` und `ImprintMagicStoneProb`, vom
selben Skript. Das Spiel schickt je Stein nur, welcher Manastein benutzt wurde und welche seiner drei Stufen herauskam: kleine Steine gehen von weiß bis
blau, Steine der Stufe 40 von grün bis gold (geprüft am Zusatz "(+n)" der Gegenstandsstufe von 17 Teilen, 24.12.2026).

`item_names.json` — Gegenstands-ID -> `[Grad, en, de, fr, es, ru, pt, ja, ko]` fuer 10.735 Gegenstaende (Ausruestung, Material, Seelen ...),
gebaut mit `Tools/aion2-dat/build_item_names.py` aus der Tabelle `Item` und den Texten des installierten Clients (Stand 2026-12-23). Ein
leerer Text heisst: wie Englisch. Grad = Skala des Charakterfensters (1 Common ... 7 Special, 0 = keiner). Genutzt vom Beute-Protokoll.
