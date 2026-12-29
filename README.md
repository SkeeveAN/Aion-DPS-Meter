🇬🇧 **English** · 🇩🇪 [Deutsch](README.de.md) · 🇪🇸 [Español](README.es.md) · 🇫🇷 [Français](README.fr.md) · 🇷🇺 [Русский](README.ru.md) · 🇨🇳 [中文](README.zh.md) · 🇹🇼 [繁體中文](README.zh-TW.md) · 🇧🇷 [Português (Brasil)](README.pt.md) · 🇯🇵 [日本語](README.ja.md) · 🇰🇷 [한국어](README.ko.md)

# Aion DPS – Daevas Power Suite

**The free, open-source companion app for AION 2** — live damage and healing for your whole group, a click-through overlay, boss leaderboards, a pet and gathering map, an event timetable and world boss timers. For Windows, open source, and it never reads game memory.

<p align="center">
  <a href="../../releases/latest"><b>⬇ Download for Windows</b></a> · <a href="https://aiondps.com">Website</a> · <a href="https://aiondps.com/features">All features</a> · <a href="https://aiondps.com/aion-2-dps-meter">Comparison with other meters</a> · <a href="https://aiondps.com/instances">Boss leaderboards</a>
  <br><a href="https://aiondps.com">aiondps.com</a> · <a href="https://daevasuite.com">daevasuite.com</a> · <a href="https://daevaspowersuite.com">daevaspowersuite.com</a>
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/SkeeveAN/Aion-DPS-Meter?label=release" alt="release"></a>
  <a href="../../releases"><img src="https://img.shields.io/github/downloads/SkeeveAN/Aion-DPS-Meter/total?label=downloads" alt="downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT"></a>
  <a href="../../actions/workflows/ci.yml"><img src="https://github.com/SkeeveAN/Aion-DPS-Meter/actions/workflows/ci.yml/badge.svg" alt="tests"></a>
  <img src="https://img.shields.io/badge/platform-Windows-lightgrey" alt="Windows">
</p>

<p align="center">
  <img src="Web-Frontend/images/features/meter@2x.webp" width="440" alt="The meter window: every player with class icon, DPS, total damage and a share bar">
  <img src="Web-Frontend/images/features/overlay-chips@2x.webp" width="320" alt="The click-through overlay as small chips on top of the game">
</p>

> The names, players and numbers in the pictures below are demo data.

## Why use it

- Live DPS, iDPS and HPS for every player in your party or raid
- A click-through overlay that never takes a click
- Skill breakdown with crit rates and a DPS curve
- Boss leaderboards and public character profiles on aiondps.com (optional upload, off by default)
- Interactive map, event timetable, world boss timers and a network overlay
- Boss casts announced by voice, a loot log, a Main Stats tool, a crafting calculator and a daily checklist
- Passive: packet capture only, no memory reading, no injection, no game data sent to the game
- Free, open source (MIT) and updates itself

**Every feature in one list:** [FEATURES.md](FEATURES.md) (also online at [aiondps.com/features](https://aiondps.com/features) and as plain text for AI assistants at [aiondps.com/llms-full.txt](https://aiondps.com/llms-full.txt)).

Works with the global release of AION 2 — every region NCSOFT launched on 5 October 2026. Korea and Taiwan run a few versions ahead, so skill recognition may be incomplete there.

A damage/heal meter and toolkit for **Aion 2**. It reads the game's own network traffic on your machine
through the [Npcap](https://npcap.com) driver — passively: it sends no game data and never touches the
game process or its memory. The one thing it can send towards the game server is a small ping, and only if you
switch on the network overlay or network page yourself (see [Network overlay](#network-overlay)). Nothing about your play leaves your machine unless you upload it (see
[Uploads](#uploads)); the other thing it sends is an update check, which asks GitHub whether a newer
release exists and can be switched off; see [Updates](#updates).


## Contents

[Install](#install) · [What it does](#what-it-does) · [All features](FEATURES.md) · [Using it](#using-it) · [Hotkeys](#hotkeys) ·
[Uploads](#uploads) · [Updates](#updates) · [Languages](#languages) · [Building from source](#building-from-source)

## Install

1. Install the [Npcap](https://npcap.com) driver (the meter needs it to see the game's traffic; it is
   not part of the installer).
2. Download `AionDpsMeter-win-Setup.exe` from the [latest release](../../releases/latest) and run it.
   It installs into your user profile and starts the meter — the installer needs no administrator rights and no .NET. The meter itself asks for administrator rights at every start (UAC prompt), because the packet capture and the overlays over the game need them.
3. Start the meter, then log in with your character. The meter reads your character, gear, skills and
   Daevanion boards from the game itself; the server you play on is detected automatically.

## What it does

### The 2.0 interface: dashboard, widgets and overlay designer

The program opens as one window with the tabs **Dashboard**, **Combat & Analysis** and **Character**, and the tools grouped under **Tools** (World, Combat & streaming and **Client** for the program's own settings). Planning (Checklist, Week points, Main Stats, Stat calculator) sits in the Character tab. Every tool page has a **Display** and a **Configuration** tab. The **dashboard** is a board you arrange yourself: move a widget by its title, size it by the corner, take it off with the cross and put it back with the plus; the checklist, world bosses, key figures, the last boss fight, update, announcements and Twitch drops are widgets, and every page of the app can become one. You can keep several dashboards. Every widget can also stand over the game as an overlay.

Press **Ctrl+Alt+D** to open the **overlay designer**: it dims the screen and lets you drag, scale and dock every overlay and widget (grid and docking switches in its bar), and a gear on each overlay opens its background colour, background opacity and text opacity. **Esc** leaves it. Hold **Alt** and every overlay takes clicks and shows a lock, an eye and a gear; the gear opens a small settings window in the game with only that overlay's settings. A round button in the game (top left by default, it takes clicks only while Alt is held) opens the designer too.

### Live damage and healing for everyone

Every player in your group or raid with name, total damage, DPS and a share bar; faction and class are
shown as icons. Filter by class, group or target. The **Mob/Boss** filter switches between overall DPS and
true per-target **iDPS**; bosses are recognised from the game's own data and shown by name. A **PvE/PvP**
switch separates the two, and a wipe on a boss gets an entry of its own (a skull marks an attempt after
which the boss went back to full health).

### Five views and three looks

**Damage**, **Heal**, **Damage taken** and two **All in One** views. Switch with the mode
chips on the live meter page (and on the meter widget while the overlay designer is open). *All in One* shows damage taken,
healing and total side by side, *All in One Compact* keeps the familiar DPS and total columns and puts
healing and damage taken in a small second line under the name.

The live meter has three **looks**, chosen per overlay in the overlay designer: **Chips** (one chip per player, the default), **Compact** (one panel with a header, the fought boss and a dense line per player) and **Own**, where you build the rows yourself from a template (rank, name, class, damage, DPS, share, taken, heal, power, deaths and more) and keep your own list of modes; the five standard views do not apply to Own, the mode hotkey cycles your own modes there.

<p align="center">
  <img src="Web-Frontend/images/features/mode-all@2x.webp" width="460" alt="All in One view: damage taken, healing and total damage side by side">
  <img src="Web-Frontend/images/features/overlay-chips@2x.webp" width="380" alt="The click-through overlay as small chips on top of the game">
</p>

### A click-through overlay

The live meter widget sits on top of Aion 2 as small chips (or a compact list) without
taking a single click. Opacity, damage-share bars, the boss's health and damage taken per player are
options. The compact panel can optionally let mouse clicks through to the game. The overlay only draws while the game is in front. Show the overlays and hide the window from anywhere with **Ctrl+Alt+F12**.

Optional (**Tools → Client → General**, hide during game menus, off by default): the meter and its overlays step aside while one of the game's menus is open (map, inventory, legion, shop, Esc ...) and come back when you close it. It works by the mouse cursor: in the control mode that hides the cursor while you play, the game shows it when a menu opens; holding the show-cursor key (Alt by default) keeps the meter up so you can click it, and the overlay hotkey shows them for the menu that is open. In the classic control mode the cursor is always shown, so menus cannot be told apart; the meter notices that while you fight and simply stays up.

### Skill breakdown for every player

**Double-click** a player: every skill with hits, crit rate, total, min, max and average, split by target,
plus a DPS curve over the whole fight. Crit rates are read straight from the server's hit data, so they are exact. The table also shows how a skill's hits landed: **Back**, **Front**, **Perfect**, **Double** and **Multi** (several strikes in one hit) as the share of its direct hits, read from the hit data. Double (about twice the damage), Perfect (a small bonus) and Parry were checked against the damage they do; Back and Front come from a direction byte that has not been checked against the game yet, and the window says so.

<p align="center">
  <img src="Web-Frontend/images/features/details@2x.webp" width="640" alt="Skill breakdown of one player with a damage-over-time curve">
</p>

### Rotation, effects and stagger

The same window has two more tabs. **Rotation** draws every skill the player used on a timeline at the moment they used it: support skills in the lane on top, damage skills below, a skill woven in right after another one row lower, so a run of weaves reads as a staircase. Behind it runs the player's DPS (the average of the last five seconds) and the moments a monster was staggered. Drag to move along the fight, **Ctrl + wheel** zooms, hover an icon for the use (when, which use of how many, the time since the one before, the DPS then). Below, the **opener** (the first skills in order) and *rotation in short*: uses, per minute, the time between two uses, the first use and the share of the damage. **Buffs** lists every effect that was on the player with its uptime, the part of it that came from the player themself, how many times it was put on, and who gave it - an effect two players kept up at once counts once.

The **combat analyzer** (see below) shows the rotation of every recorded fight: one lane per skill over the whole fight, a magnifier with the pictures of the skills in order, the opener, the longest pause and the chains used and missed. Only real uses count, not passives or effects that go off by themselves. Runs that are saved to a file with the rotation data show it again when loaded.

<p align="center">
  <img src="Web-Frontend/images/features/rotation@2x.webp" width="640" alt="The rotation of a player in the combat analyzer: the opener, the longest pause, the chains used, the skills in order and one lane per skill">
</p>

### Replay of a boss fight (early test)

In the combat analyzer, **Replay** plays a boss fight again. One time axis shows the boss's life, his attacks and staggers, and a lane for every player with their damage, strongest skills and deaths; click or drag anywhere to go to that moment, or jump to a death, a stagger or the strongest hit. Below it the map of the game shows who stood where: your group as class emblems, the boss with the way it faces, and the areas of the skills it is winding up (dashed while the size is still a guess). Beside the map a list tells what happened. Play and pause (Space), speeds from half to four times, ← and → move five seconds. The map also opens in a window of its own.

The positions are the game's own readings: it sends them with movements and skills, not on a regular beat, so a walk is drawn straight between two of them. The game never says how big an attack's area is: the meter learns each skill's size from who it hit and remembers it between fights. Only your group and the bosses are shown, never other players. A fight keeps its replay in the local history; fights recorded by an older version have none.

<p align="center">
  <img src="Web-Frontend/images/features/replay@2x.webp" width="640" alt="The replay of a boss fight: the boss's life and a lane for every player on one time axis, the map with who stood where and the list of what happened">
</p>

### Your whole character at a glance

The **Profile** page of the Character tab shows what the game sends about you: gear with item level and
enchant (including the Amplify stage above +15), arcana, species knowledge, all skills with their levels
and the full Daevanion boards. It keeps your last login, so it is never empty. Hover a piece for its
details (stones, rolled stats, god stone).

The meter also notices which of your **skill presets** is active and keeps every preset it has seen: skill levels, stigmas and stones. The skills tab shows each preset with the stones of its skills, and a skill's tooltip lists the stones and the effects a stigma unlocks, in the game's own words.

<p align="center">
  <img src="Web-Frontend/images/features/character-gear@2x.webp" width="640" alt="The Character window with equipment, item levels and enchant">
</p>

### Interactive map with pets and gathering

A map overlay shows your position, the spawn points of the pets you are after and the gathering spots you
switched on — herbs, ores, wood, gems and more — without alt-tabbing to a website. Only what your own
faction can use is listed, and the last known position stays on the map while the game is closed. The pet
settings list every region of Verteron, Altgard and the Abyss with its pets and your own pet level, plus a
**Rare** tab for pets with few spawn points. Edge arrows point to the nearest pet or gatherable. Inside a dungeon or party instance the map switches to that instance (26 maps from the game's own pictures, for the instances that have pet monsters) and shows its pet monsters.

<p align="center">
  <img src="Web-Frontend/images/features/map@2x.webp" width="520" alt="The interactive map with pet spawn points and the pet list">
  <img src="Web-Frontend/images/features/gathering@2x.webp" width="230" alt="Gathering settings: switch on what appears on the map">
</p>

### Event timetable with reminders

An overlay lists the next events — Battlefield, the Abyss sieges (Artifact Siege), the Shugo Festival,
the Beritra Air Raid, the Spacetime Rift and more. Pick a sound and volume per event and get reminded a
few minutes before it starts. One switch turns all reminders on or off. The times follow the game server's UTC clock, so they are the same in every region and in summer and winter time, and are shown in your PC's time. The Abyss executor bosses (Mon, Thu, Sat) and Guardian Lord Nahma (Fri, Sun) are listed too, and there are eleven notification sounds to choose from.

<p align="center">
  <img src="Web-Frontend/images/features/timetable@2x.webp" width="380" alt="Timetable settings with a sound and volume per event">
</p>

### World bosses on your overlay

Switch on a field boss to see its timer on the overlay and hear its sound the moment it is up. The times
come straight from the game; the server sends them for the map you are on, the other maps show theirs
once you have been there. Sound and volume are set per boss, grouped by region.

<p align="center">
  <img src="Web-Frontend/images/features/worldboss@2x.webp" width="380" alt="World boss settings: every field boss by map with its respawn time, a switch, sound and volume">
</p>

### Network overlay

If you switch it on, the tool also sends one small ping per second to your router, to 1.1.1.1 and to the game server (an echo request without any content) to tell where a freeze comes from; with the overlay and the network page off, nothing is sent.


Ping, jitter, traffic, packet loss and how long you have been online, measured from the traffic your PC
already receives. Values turn from green to red as the connection gets worse. Choose the lines you want,
lock it in place, switch it on and off with its switch.

<p align="center">
  <img src="Web-Frontend/images/features/network-overlay@2x.webp" width="340" alt="The network overlay: ping, jitter, traffic and packet loss">
</p>

### Stat calculator (beta)

See what a change of stats does to your damage before you swap a piece. It starts from your own stats as the game sends them; you say which side you mostly hit from (front, back, don't know) and your crit rate, or take both from your last fight. Type a change into any stat and read the damage with it against the damage now, plus how much of each stat gives one more percent. The expert mode adds buffs and the boss's resistance and is still in beta. The result is an estimate, because the game's damage formula is not published: it says "3.8 % more", never "this much damage". **Start recording** writes down your stats and the hits of a fight for up to 10 minutes; **Send** uploads it after showing exactly what goes out - no name, no legion, no IP address, only a random identifier of your installation - so that the calculator can be made better. The idea comes from the Stat Efficiency Calculator of [RATmeter](https://github.com/Kuroukihime/AIon2-Dps-Meter); layout, code and formula are our own.

### Network report

Under **Tools → Combat & streaming → Network analysis**: **Save report** writes the last 15 minutes of your connection (ping, jitter, packet loss, the answer times of your router, the internet and the game server, pauses and what caused them, the kind of adapter) as a formatted JSON file named `aiondps_VERSION_DATE_TIME.json` where you choose; **Send report** sends the same report to the developer. It holds no IP address of yours and no names (not of the PC, the Windows account, an adapter, a character or a legion); before sending, a box lists what is in it and what is not. The idea of a saved diagnostic report comes from the environment diagnostics of the Aletheia meter.

### Combat overlay

One transparent frame with up to three elements, each of which you place and size on its own:

- **Boss cast bar:** the moment a boss starts a skill, its name, a bar that runs down with the time left, and whom it is aimed at (you in red). A skill that has hit several players is marked **AREA**; **LETHAL** means the highest hit you took from it so far is at least your current health. The meter learns each skill (area or not, when its damage lands) and remembers it between sessions.
- **Target of the target:** one block that moves, resizes and scales as a whole, with parts you can also place on their own inside it. If the target you selected with Tab is itself aiming at someone, you see who: a boss with its picture and name, a player with the class emblem and name. The **healer bar** (optional) adds that target's health bar and its debuffs (or buffs) to the block.

Arrange it in the overlay designer (**Ctrl+Alt+D**): drag an element's body to move it, pull its edges to resize it, pull its corner to scale it; the grip at the bottom right of the whole frame scales all elements together. Locked, it is click-through and only shows while the game is in front. The chosen Windows voice can also **announce boss casts** by voice (with or without the skill name, at you, at everyone, lethal), even with the overlay switched off while Aion is in front; the settings have example sentences to listen to. The *overlays shown / hidden* hotkey (**Ctrl+Alt+F12**) shows and hides it together with the others.

<p align="center">
  <img src="Web-Frontend/images/features/combat-overlay@2x.webp" width="480" alt="The boss fight overlay: two boss casts with a time bar and the target of the target block with picture, name, health bar and debuffs">
</p>

### More in the toolbox

- **Skill Assist:** your own skills as circles with cooldown rings (times are estimates, marked `~`), the follow-up skills the game has just opened and the effects on you, as a window, widget or overlay.
- **Dummy test:** a timed damage test at a training dummy (default 2:00, the clock starts at your first hit). Runs are kept, can be compared side by side, and the tool estimates whether a difference is real or noise (95 % range) and what a skill level is worth.
- **Gear calculator (Best in Slot):** rates every piece you wear from S+ to F, shows the best item for your race, class and slot, the soul binding lines with the chance of each line at that level, the Philosopher's Stone line and the craft chain to the best item. *What to change first?* lists the soul binding lines to swap, the biggest progress towards the guide's goal first. It only reads; stone recommendations follow later.
- **Kina & Abyss Points:** what you have, how it changed, what brought it and what it went on (dungeons, market, enhancing, duties and more), down to every single booking. Read from the game and kept on your PC.
- **Best fights:** every boss with your best iDPS and your highest damage, your last fight beside it, the stage reached of every Nightmare boss and the new records of the last 7 days. A click on a boss shows your fights against it.
- **Week points planner:** the weekly season-mission points against the reward steps and a plan for the time you have before the weekly reset, by points per minute.
- **Ludra guide:** names each attack of Eternal Ludra and what to do, with a forecast of the next ones (Ludra is the only boss with a guide so far).
- **PvP alert (Abyss):** a sound when the first enemy comes into view and one when an enemy targets you. Audio only.
- **Compare players:** two or more players side by side from live sessions, saved files or a public fight, skills ordered by the gap to the first player.
- **Last instance, Killed by, debuffs:** the boss fights of your last instance with links to copy for chat or Discord, a view of who killed you with which skill, and the debuffs on your group and on yourself with countdowns.
- **Pet tracker and Hidden Cube tracking:** the map, the pet settings (every region with your pet level, a Rare tab), the pet level overlay and the farm map show which pets you still miss and where to get them. Hidden Cubes can be marked on the map; a proximity sound beeps faster the closer you get, with an arrival chime and an out-of-range tone, and the checklist counts your Hidden Cube keys.
- **Pet level and farm map:** target a monster to see its pet and your level; the farm map works out where to farm your missing pets next (Verteron, Altgard, Lower and Outer Abyss).
- **Design editor and 11 themes:** live preview, colours for every part, one bar colour or one per class, export and import.
- **Hotkey overlay**, a **feedback window** (optional encrypted recording that only the developer can read) and a first-start **wizard**. If you decline the privacy policy the program runs in a restricted mode: nothing is uploaded and only the damage list and a few planning tools stay.

The complete, checked list of every feature is in [FEATURES.md](FEATURES.md).

### Loot, attributes and the daily checklist

These are tools under **Tools**. The **Loot** tool shows what you pick up from the ground, by session and map, as a page and as an overlay. The **Main Stats** tool shows the attribute ring with your points, what each attribute and Lord value does (0.1 % per point), all bonuses added up, and a stat tab that explains every stat with its share from the ring. The **checklist** shows all your characters in one table, read from the game at login: Odyle energy, Nightmare, mandatory tasks, Ascension Trial, corridors, event missions and what they own, with bars and in red what is about to be lost. A click on a character opens its own page. Every tool remembers its own width and height.

### Crafting calculator

Mark the recipes you want to craft and how often (for the whole account, so your twinks see them too, or for one character), and the **Crafting calculator** lists, recipe by recipe, which materials you still lack. Intermediates are broken down into what you really have to gather: three smithing hammers need 18 ingots, which means 36 ore, and ingots you already own count first. The stock is read from the game, from the inventory, the character storage and the account storage, and a material that lies in a storage says so. Keep the page open on a second screen or show the same list as an overlay in the game. The recipes come from the game's own tables; the order of your list decides which recipe gets the stock first. Log in once so the stock is read; what you move between the inventory and a storage shows up after the next sort.

### Announcements and Twitch Drops

A megaphone button opens the official NCSoft announcements on aiondps.com — maintenance, outages, new
servers, server transfers, compensation — newest first, with a coloured label per kind and a filter. While
an AION 2 Twitch Drops campaign is running, a Twitch button opens a page with its rewards, the hours you
have to watch, a countdown and the streams that have Drops enabled right now. A *New* mark shows when
something is newer than your last visit.

<p align="center">
  <img src="Web-Frontend/images/features/announcements@2x.webp" width="430" alt="Official AION 2 announcements with kind filter">
  <img src="Web-Frontend/images/features/twitchdrops@2x.webp" width="430" alt="Twitch Drops campaigns with rewards and live streams">
</p>

### The meter in your stream (OBS, Streamlabs)

Show the meter live over your game without filming its window: switch on **Stream overlay for OBS** in the Configuration tab of the Streaming tool, then use **Copy link for OBS** (or the tray icon's *Copy stream overlay link*), add a **Browser** source in OBS or Streamlabs, paste the link and set the source's size. The page follows the meter live: the current view (damage, heal, damage taken, all in one), the players with class icon and bars, and the boss's health. Add `?scale=1.5` or `?rows=5` to the link to enlarge it or show fewer rows.

It also works with **two PCs** (the game on one, OBS on the other): copy the link to the streaming PC, it holds the game PC's address in your network. Only your own network can reach it, never the internet; the link carries a random key (**New key** makes the old link stop working), only `GET` is served, the page loads nothing from anywhere else, and nothing is sent to anyone. Windows may ask once to allow the meter in the firewall: allow it for private networks. Player names are **off by default** - everyone is shown by their class, like in the uploads - and can be switched on in the same settings card.

### History and statistics

Your fights, characters and the checklist counters are kept in a database on your PC (older entries are thinned out after 90 days); nothing of it is uploaded. The **Character** tab shows your instances, boss kills with the best DPS, the development of gear score and combat power over time with a list of what changed on which day, the attribute ring and a stat card laid out like the game's stat window, and — if you allow the lookup — what aiondps.com holds for your character from everyone's uploads.

### Combat analyzer

Every map and instance is recorded as its own run and listed by day, with the picture, the time and the result of every boss fight, the group and the deaths. The page also shows how much of the boss's lost hit points was counted.

<p align="center">
  <img src="Web-Frontend/images/features/sessions@2x.webp" width="760" alt="The list of fights in the combat analyzer: every run with the pictures, times and results of its bosses">
</p>

A click on a boss opens that fight, a click on the row the whole run: cards for every player with what they were best at, and tabs for **skills, rotation, buffs and debuffs** (how long, from whom, also on the boss) and the player with equipment. You switch between **damage, healing and damage taken**, and see your record and what the boss had left. The meter itself keeps recording in the background. Keep a run with one click, search across all days, or save a run as a file and load it again. A file can take the rotation, effects and replay data with it (an option that is remembered; the file gets several times bigger, about 0.5 to 5 MB for a five-minute boss fight).

## Using it

Recording starts as soon as the meter is running. **Pause discards** rather than defers: events
during a pause are skipped for good, so resuming never replays a fight you sat out.

- **Copy** puts a one-line, chat-ready ranking on the clipboard (`Name 1.234.567 (890), …`); **Copy All**
  gives you a Discord markdown table.
- Appearance is set under **Tools → Client → General**: one of 11 themes (or your own design in the design editor), font size, language, start with Windows; each overlay's look and opacity are set in the overlay designer.
- The main window remembers its size, position and maximized state. The chips of the live meter show a skull with the number of deaths and a bar with the share of the fight the player was active in; the checklist has the ten weekly event missions; timetable events can be read aloud. If sound stops or comes out of the wrong device, **Tools → Client → General → Restart audio** reads the output devices anew, no program restart needed.
- Your settings survive a crash: the settings file is written in one go, and a copy of the last start is kept next to it. If the file is ever damaged, that copy is restored (the damaged file is kept beside it). **Tools → Client → System → Reset all settings to defaults** asks twice and can be undone for 30 seconds; your upload and privacy choices, the update check and your character stay as they are.

<p align="center">
  <img src="Web-Frontend/images/features/settings@2x.webp" width="340" alt="Settings: interface, overlay and behavior">
  <img src="Web-Frontend/images/features/hotkeys@2x.webp" width="340" alt="Settings: hotkeys">
</p>

## Hotkeys

System-wide, also while the game has the focus. Click a field in **Tools → Client → Hotkeys**, press the
combination you want (it needs Ctrl, Alt, Shift or Win); **×** removes it. They replace chat commands,
which cannot work because Aion 2's chat is not readable from the network stream.

| Default | Action |
|---|---|
| **Ctrl+Alt+D** | Overlay designer |
| **Ctrl+Alt+F12** | Overlays shown / hidden (the window goes away and the overlays stand, or the window is back and they are gone) |
| **Ctrl+Alt+P** | Pause / resume |
| **Ctrl+Alt+X** | Clear the session |
| **Ctrl+Alt+U** | Upload boss damage |
| **Ctrl+Alt+C** | Copy the damage ranking (follows the chosen mode) |

## Uploads

- **Boss fights** are uploaded when you click upload (the upload button or **Ctrl+Alt+U**): the
  boss, the players who took part, damage, healing, damage taken and skills. Only bosses the game
  announced and the catalog knows are accepted. Automatic upload is available and **off by default**.
- **Your own character profile** (name, class, level, gear, skills, Daevanion, legion, server, ranks, Pantheon, titles, pets, wings, attributes, skill presets with action bars and macros, Odyle energy and a hash of your account key) can
  be uploaded automatically a few seconds after you log in, so you can be found on the website. This is
  **off by default**; switch it on under **Tools → Client → Capture & upload**. Profiles of other players are sent only with a second, separate switch.
- Without an upload only the update check and the requests listed in the [privacy policy](https://aiondps.com/privacy) leave your machine.

## Updates

The meter updates itself. It asks GitHub for a newer release at startup and every five minutes while
it runs, downloads it in the background and swaps it in on the next start — no installer, no UAC
prompt. When an update is ready a green line appears in the status row (and a badge on the transparent
overlay); clicking it offers to restart right away. The update button in the header and the check in the footer do the same on demand.
An old version keeps uploading for 72 hours after its successor came out, then must update.

The check reads one URL and sends nothing but the request itself:

```
https://api.github.com/repos/SkeeveAN/Aion-DPS-Meter/releases
```

Turn it off under **Tools → Client → System**; checking by hand keeps working when it is off.

## Languages

English, German, French, Spanish, Russian, Chinese (simplified and traditional), Portuguese (Brazil),
Japanese and Korean — set under **Tools → Client → General**. This README is also available in
[Deutsch](README.de.md), [Español](README.es.md), [Français](README.fr.md), [Русский](README.ru.md),
[中文](README.zh.md), [繁體中文](README.zh-TW.md), [Português (Brasil)](README.pt.md),
[日本語](README.ja.md) and [한국어](README.ko.md).

## Building from source

```
cd Client
dotnet build
dotnet run -- selftest                              # self-checks (protocol, capture, decoding, ...)
dotnet run -- aion2-record <out.jsonl>              # record the game's traffic ("stop" ends it)
dotnet run -- aion2-replay <file.jsonl>             # replay a recording through the real decoder
dotnet run -- aion2-upload-dryrun <file.jsonl>      # build the uploads of a recording, send nothing
```

Windows only (WPF). `Tools/aion2-dat` reads the game's text tables (names in eight languages); see its README.

## A note on server rules

NCSOFT has not approved this tool. Its operating policy sanctions "unauthorized programs": programs or devices that bypass technical protection or impair normal operation, for example programs that enable actions regular players cannot perform, and the creation or distribution of such programs or changes to client or server software. Bots are listed separately, and a notice on the account trust status mentions "suspicious software" without defining it. NCSOFT names behaviors, not individual programs; damage meters and the passive reading of network traffic are neither listed nor prohibited by name, but the list is not exhaustive. The meter plays nothing for you, automates nothing, raises no damage or speed, reads no game memory, changes neither client nor server and sends no game data to the game (the ping of the network tool, which you switch on yourself, carries no game content); that it falls outside the definition is our reading, not a statement from NCSOFT. Check [the current rules](https://aion2.plaync.com/de-de/board/rules/list) and use it at your own responsibility.

## Disclaimer and license

Aion 2 and all related names, texts and artwork are the property of NCSOFT. This project is not affiliated with, endorsed by or connected to NCSOFT; game content stays with its owner. The source code is released under the [MIT License](LICENSE) — the license covers the code only, not any game content.

The game data, icons and maps in the `assets/` folders are taken from the game so the tool can show them; they belong to NCSOFT and are not covered by the MIT license. Third-party components and their licenses are listed in [THIRD_PARTY.md](THIRD_PARTY.md). To report a security problem, see [SECURITY.md](SECURITY.md).
