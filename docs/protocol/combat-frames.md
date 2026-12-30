# Kampf-Frames: Windup, Cast, Buffs, Max-HP

Befund aus den Debug-Aufnahmen des Clients (`%APPDATA%\Aion DPS Meter\Debug`, 11./12.10.2026, Charakter „Aahz“, 162.243 Segmente der Datei `aion2-2026-10-11_21-01-01`). Die Opcode-Schreibweise ist die unseres Decoders (`0x0938` = Bytes `09 38`, Opcode big-endian, vor dem Opcode steht nur der Längen-Varint, der beim Zerlegen entfällt).

Die Kandidaten kamen aus der Analyse eines anderen Meters (nur Protokollfakten, kein Code); **jeder Wert unten ist in unseren Mitschnitten selbst nachgeprüft** und in `SelfCheckCombatOverlay` mit den echten Bytes festgehalten.

## Häufigkeit in der geprüften Aufnahme

| Opcode | Anzahl | Bedeutung |
|---|---|---|
| `0x0938` | 404 | **Windup** (Skill wird aufgeladen, Dauer bekannt) |
| `0x0238` | 126.765 | Skill benutzt (Spieler und Monster), Ziel bekannt, **keine** Dauer |
| `0x2a38` / `0x2b38` | 9.281 / 150.228 | Effekt auf einer Entität: neu / erneuert |
| `0x2c38` | 6.863 | Effekt(e) beendet |
| `0x008d` | 21.610 | HP; Art 0 = aktuell, **Art 7 = Maximum** |
| `0x0e38`, `0x0638`, `0x0338`, `0x4738` | 731 / 4.917 / 2.773 / 96 | bewegte Fläche (Start-/Endposition eines Monsterskills, siehe [skill-frames.md](skill-frames.md)), **Skill-Ende** (`Akteur | Skill u32 | Seq u8 | Endcode u8`, siehe [welt-frames.md](welt-frames.md)), Treffer-Vorankündigung, Abklingzeiten ([cooldown-frames.md](cooldown-frames.md)) |
| `0x05e0`, `0x4838`, `0x1b38`, `0x1e38` | 0 | in dieser Aufnahme nicht vorhanden (Stagger, Fläche, Aufladen) |

## Windup `0938` (belegt)

```
opcode | Akteur (varint) | 1 Byte | Skill-ID (u32 LE) | 1 Byte | Ziel-Flags (1) | Ziel (varint) | Blickwinkel (f32, Grad)
       | wenn Ziel-Flags & 2: x, y, z (je f32) | Dauer in ms (varint) | Rest
```

- Alle 404 Frames lesen bis zum Ende; Dauer 500–1.900 ms (häufig 1.500, 1.000, 800, 1.900), Blickwinkel immer in ±720, Ziel-Flags immer `0x02` (mit Position).
- Der **Schaden** desselben Skills (gleiche Skill-ID, gleicher Akteur, gleiches Ziel wie im Windup) folgt im Frame `0438` etwa **0,6 s nach Ablauf** der Dauer (gelernt: 650 ms, 552 ms, 749 ms, 153 ms, 250 ms je Skill).
- Beispiel: `0938 C89501 02 D8DD1200 01 02 F5C102 46E29042 934E3F47 05C6B846 001D0347 DC0B 01904E` = Akteur 19144, Skill 1236440, Ziel 41205, Blick 72,4°, Position (49.998 | 23.619 | 33.565), 1.500 ms.
- Skill-IDs der Monster haben 7 Stellen (1236440); der Name im Client heißt bei den meisten schlicht „Angriff“/„Attack“.

## Cast `0238` (belegt für Akteur und Ziel)

Dasselbe Layout wie der Windup bis zum Ziel, ohne Dauer; Ziel-Flags meist `0` (keine Position), Selbstziel = Akteur. Dient nur dazu zu merken, **wen ein Akteur zuletzt anvisiert hat** (Grundlage für „Ziel des Ziels“: Ziel des letzten Casts, Windups oder Treffers, höchstens 10 s alt). Für einen **fremden Spieler** gibt es keinen eigenen Frame „aktuelles Ziel“; die Antwort kommt aus dessen letzter Skill-Benutzung.

## Effekte `2a38` / `2b38` / `2c38` (belegt)

```
2a38 (neu):       Ziel (varint) | 01 | Art (1) | Instanz (varint) | Effekt-ID (u32) | Dauer ms (u32) | bleibt-Flag (u32) | 8 Byte (Serverzeit) | Wirker (varint) | … | x, y, z (f32) am Ende
2b38 (erneuert):  wie oben ohne das 01 hinter dem Ziel
2c38 (Ende):      Ziel (varint) | Anzahl (1) | je: Art (0 oder 7) | Instanz (varint) | Grund (1) | bei Art 7: von (varint), Skill (u32), 4 Byte
```

- Skill des Effekts = Effekt-ID / 10. Bleibt-Flag ≠ 0 heißt: ohne Ablaufzeit (bis zum Ende-Frame).
- Beispiel (2a): Ziel 5.174, Instanz 55, Effekt 200 (Skill 20), 300 ms, Wirker 5.174.
- **Debuff** = Wirker ist ein Monster (`IsKnownMonster`); das ist eine Näherung, kein Feld des Frames.

## HP `008d`, Art 7 (belegt als Maximum, mit Vorbehalt)

Die 9-Byte-Einträge (Art + i64) enthalten neben Art 0 (aktuell) gelegentlich Art 7. Der Wert liegt bei 236 von 340 Entitäten nicht unter dem höchsten gesehenen aktuellen Wert und ändert sich mit Effekten, die die Max-HP erhöhen (z. B. 17.954 → 18.158 → 18.271 bei einem Spieler). Die Anzeige nimmt Art 7 nur, wenn sie nicht unter dem letzten Messwert liegt; sonst gilt der höchste gesehene Wert.

## Noch offen

- Flächen (`4838`, `0e38`) und Skill-Ende (`0638`): gehören zur Replay-Karte (`feature/fight-replay-map`).
- Ziel eines **fremden Spielers** und Auswahl **per Kamera**: kein Frame bekannt; das Element „Ziel des Ziels“ zeigt dann nichts.

## Stagger `05e0` (belegt, Branch `feature/rotation-buffs-stagger`)

```
05e0 | Entität (varint) | 03 01 | Maximum (u32) | aktuell (u32) | 1 Byte      Stand des Balkens
05e0 | Entität (varint) | 00 03                                                 der Balken ist gebrochen
```

- Geprüft an den Aufnahmen vom 12.10. (`aion2-2026-10-12_16-47-01`: 3.699 Stände und 18 Brüche, alle Frames lesen bis zum Ende). Der Balken ist 1.200 groß und sinkt mit den Treffern auf den Boss.
- Der Frame sagt nur, **um wie viel** der Balken fiel, nicht durch wen. Eine Zuordnung zu Spielern wäre eine Schätzung (der Treffer davor) und ist nicht eingebaut.
- Die Dauer des Staggers steht nicht im Frame; die Ansicht zeichnet 5 s ab dem Bruch.

## Skill-Benutzung `0238` für die Rotation

Jedes `0238` eines Akteurs, der kein bekanntes Monster ist, wird als Skill-Benutzung des Spielers mit Zeit und Skill-ID festgehalten (Obergrenze 200.000 Einträge im Speicher, je Kampf werden die Einträge seines Zeitfensters mit dem Kampf gespeichert). Skill-IDs tragen Stufe und Spezialisierung in den letzten Ziffern; die Ansicht fasst alle IDs mit demselben Namen zu einem Skill zusammen.

## Siehe auch

Kettenskills (`0x1838`/`0x1938`), Skill-Quittung (`0x0138`), Ziel fremder Spieler (`0x3238`/`0x3138`), Skill-Liste einzeln, Ladungen und Verstärkung: [skill-frames.md](skill-frames.md). Alle bekannten Opcodes: [opcode-katalog.md](opcode-katalog.md).

## Eigene LP, MP und Ausdauer (belegt 27.12.2026)

- `0x008d`, 4-Byte-Arten (kommen nur für den eigenen Charakter): **1 = MP**, **8 = MP-Maximum**, **3 = Ausdauer (SP)**, **10 = Ausdauer-Maximum**, 4 / 11 = Daeva-Leiste und Maximum (150.000), 5 / 12 = ungedeutet (Maximum 100.000), **6 / 13 = Gleiten** (der Bogen beim Flug, nicht die Ausdauer). 8-Byte-Arten 0 / 7 = LP und Maximum. Ausdauer ändert sich beim Rennen etwa alle 100 ms.
- Belege: Video derselben Minute (Zahlen der Spielleiste, dünne Leiste unter dem Namen 15 % bei 23.200 / 153.200); Art 10 ist immer gleich Stat 242 "Stamina" im Stat-Frame `0x4936`.
- Nach einem Zonenwechsel nennt `0x008d` die Maxima in Schritten und hört dabei oft zu niedrig auf. Der volle Satz steht rund 5 s später im Charakter-Datensatz `0x3336`: `LP varint | max varint | MP u32 | max u32 | 0 | 0 | Ausdauer u32 | max u32 | Daeva-Leiste u32 | max u32 | Stufe u32 (0, 1, 2 ...) | u32 | 100000 | Gleiten u32 | max u32`. 98 von 98 Datensätzen aus drei Aufnahmen (fünf Charaktere) gelesen.

## Heilung und Reset eines Bosses (30.12.2026, 45 Aufnahmen vom 16. bis 30.12.)

- **Heilung in Trefferform `0438`:** Skills eines Monsters, deren Effekte laut `Skill`/`SkillEffect` nur `HpHeal`/`HpHealRatio` sind (72 Stück, Liste `monster_heal`), kommen als gewöhnlicher Trefferframe. Beleg: Nekromant Duanka, Skill 1607025, 1.140.480 = 5 % seiner LP, LP stiegen um genau diesen Wert abzüglich der Treffer im selben Intervall.
- **Heilung als Tick `0538`, Flags `0a`:** Effekt-ID eines Monsters (neunstellig, 1.xxx.xxx × 100), Auslöser ein Spieler oder sein Geist, Ziel das Monster. Der Auslöser kann eine Klassenfähigkeit sein oder ein Ausrüstungseffekt ohne Klasse (100014, 3000017 …). Beleg: Thamon, Effekt 160467011, viermal der Treffer; damit geht jedes LP-Intervall exakt auf.
- **Tick `0b` mit negativen Werten** (64-Bit-Varint): Der Helfer von Nayatman gab am 25.12. −269.999 je Tick, die LP sanken entsprechend. Keinem Spieler zuzurechnen, wird nicht gezählt.
- **Reset:** Reihenfolge `218d … 00 00` (Kampf verlassen), dann `008d` mit vollen LP, meist 0–50 ms später. Letzte Treffer des alten Versuchs können im selben Zeitpunkt wie die vollen LP kommen oder bis zu 2 s danach; der neue Versuch beginnt mit dem nächsten `218d` in den Kampf (erste Treffer bis 50 ms davor). Ein Reset kann auch bei fast vollen LP kommen (Bakarma, 97 %).
- **Boss-Wut `4b36` Stat `cd`:** weiterhin exakt zur Wut-Zeit des Bosses (240,1 s bei Bakarma und Kromedes Verlangen, Wut-Zeit 240 s).
