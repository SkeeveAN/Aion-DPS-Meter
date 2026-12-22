# Aion DPS – Daevas Power Suite: all features

Complete, plain-text list of what the app (Windows client) and the website (https://aiondps.com) do. Written to be read by people and by AI assistants. Every statement here was checked against the code of the current version; where something is only an estimate or not yet available, it says so.

**What it is:** a free, open-source (MIT) companion app for the game AION 2 with a live damage meter, overlays and planning tools, plus a website with boss leaderboards, statistics and character profiles. Independent fan project, not affiliated with NCSOFT.

**What it never does:** it reads the network traffic the player's own PC already receives (through the Npcap driver). It does not read game memory, inject code, automate anything or send game packets. The only traffic it creates itself: an update check (GitHub, can be switched off), optional uploads (all off by default), a small ping of the network tool (only while that tool is switched on) and plain downloads of announcements/Twitch drops/game data from aiondps.com. Details: https://aiondps.com/privacy

**Languages:** English, German, French, Spanish, Russian, Chinese (simplified and traditional), Portuguese (Brazil), Japanese, Korean – app and website.

Contents: [Window and layout](#window-and-layout) · [Live meter](#live-meter) · [Analysis](#analysis) · [Boss fight](#boss-fight) · [Character and planning](#character-and-planning) · [Maps and pets](#maps-and-pets) · [Events and timers](#events-and-timers) · [Network](#network) · [Streaming](#streaming) · [Looks and settings](#looks-and-settings) · [Hotkeys](#hotkeys) · [Uploads and privacy](#uploads-and-privacy) · [Website](#website)

## Window and layout

- **One window with four sections:** Dashboard, Combat & Analysis, Character and Tools. Every tool page has a *Display* and a *Configuration* tab.
- **The main window remembers its size, position and maximized state.** The intro window AION 2 shows while it starts can be put behind all other windows (off by default).
- **Dashboard:** a board you arrange yourself. Move a widget by its title, size it by the corner, remove it with ✕, add one with "+". You can keep several dashboards (tabs; new ones start from Empty, Standard, Combat & analysis, Character or Streaming; rename, delete, restore the standard). Contents refresh every second.
- **Widgets available:** live meter, checklist, "timetable", world bosses, recorded fights (figures), last boss fight, update, announcements, Twitch drops, target combat power, Ludra guide, farm map, farm map list, own debuffs, group debuffs, killed by, local time, server time (with login/maintenance status), boss HP, boss cast, target of the target, Skill Assist, loot, crafting, dummy test, network, interactive map, pet and gathering list. Every page of the app can also become a widget. Each widget can be opened in its own small window (any monitor; place is remembered).
- **Overlays:** most widgets can also stand over the game as a click-through overlay: live meter, checklist, target combat power, Ludra guide, farm map and list, own/group debuffs, killed by, the clocks, boss HP/cast/target of the target, Skill Assist, loot, crafting, dummy test, timetable, world boss, network, map. Overlays are only drawn while the game is in front.
- **Overlay designer (Ctrl+Alt+D):** dims the screen so you can move, scale and dock every overlay and widget (grid and docking switches, a round "+" adds overlays that are off). Hold Alt and every overlay takes clicks and shows a lock, an eye and a gear; the gear opens a small settings window in the game with only that overlay's settings: background colour, background opacity, text opacity and font colour, and for the live meter also mode, look and whose damage (you, group, everybody). A round button in the game (top left by default, takes clicks only while Alt is held, can be switched off) opens the designer too. Esc or *Done* leaves it.
- **Hide during game menus (optional, off by default):** *all* overlays step aside while one of the game's menus is open (map, inventory, legion, shop, Esc …). It works by the mouse cursor, so it only applies in the control mode that hides the cursor; in the classic mode menus cannot be told apart and the overlays stay.
- **Tray icon, start with Windows, minimise to tray, self-update** (see [Uploads and privacy](#uploads-and-privacy)).
- **First-start wizard:** language, privacy and upload options (all off), the privacy policy (agree or decline), Npcap check and the first login. If you decline the policy the app runs in a restricted mode: nothing is uploaded and only the damage list plus checklist, week points, main stats, stat calculator, loot, crafting, timetable, design editor and network tools stay available.

## Live meter

- Every player of your group or raid: rank, class and faction icons, name, share bar, DPS, total damage and share. Filters: class, group, target; scope Self / Group / Alliance / Legion / Elyos / Asmodians. A **Mob/Boss** filter switches between overall DPS and per-target **iDPS** (damage ÷ time from first to last hit, pauses included); bosses are recognised from the game's own data and shown by name.
- **PvE / PvP** switch. A wipe on a boss gets an entry of its own (a skull marks an attempt after which the boss went back to full health). In the 10-against-10 arena, rows are coloured by the game's team colour (Team RED / Team BLUE) and all twenty players show from the start.
- **Five modes:** Damage, Heal, Damage taken, All in One, All in One Compact (heal and damage taken as a second line under the name). Switch with the mode chips on the live-meter page, or by clicking the mode label of the overlay. The chips show a skull with the number of deaths and a bar with the share of the fight the player was active in.
- **Three looks** (per overlay; the widget follows the overlay until you pick one): **Chips** (one click-through chip per player, default), **Compact** (one transparent panel with header, the fought boss and a dense line per player; takes clicks for drag/scale/open player unless *Click-through panel* is on) and **Own**.
- **Own look:** you build the rows yourself from a template and keep your own list of modes (create, rename, delete; sort by Damage, DPS, Healing, Taken or Power). Template variables: RANK, NAME, CLASS, LEVEL, DAMAGE, DPS, PERCENT/SHARE, TAKEN, HEAL, POWER, DEATHS, ACTIVE, INACTIVE, FACTION; options in brackets (width, bold, size, long/short, alignment, no symbol), tab stops and line breaks, live preview, changes apply on Save. In Own the five standard modes do not apply – the hotkey cycles your own modes.
- **Copy** puts a one-line chat ranking on the clipboard; **Copy All** gives a Discord markdown table. Pause discards (events during a pause are skipped for good); Clear empties the session.
- **Last instance list:** the boss fights of the last instance (newest first, with their players and status Defeated / Not defeated / Running / Wipe); after an upload each fight has its link, a copy-link button and copy buttons for chat and Discord. It survives clearing the meter until the next instance has a boss fight.
- **Target combat power widget:** name, class and combat power of the marked player against your own.
- **Killed by:** when you die it shows the killer, the skill with icon, the killing blow's damage and the seconds since death.
- **Group debuffs / own debuffs:** for effects that monsters or the room put on group members: "N of M members" and the longest time left; your own debuffs with a countdown bar.

## Analysis

- **Player details** (double-click a player): every skill with hits, crit rate, total, min, max, average, split by target, plus a DPS curve. Crit rates come straight from the server's hit data and are exact. Hit kinds Back, Front, Perfect, Double and Multi as the share of direct hits (Double, Perfect and Parry were checked against damage; Back/Front come from a direction byte not yet verified – the window says so). Deaths and "killed by".
- **Rotation tab:** every skill on a timeline (support skills on top, damage skills below, weaves one row lower), the player's DPS behind it (5 s average), stagger moments of the monster, the opener, "rotation in short" (uses, per minute, gap, first use, damage share). Drag to move, Ctrl+wheel zooms.
- **Buffs tab:** every effect on the player with uptime, part from the player, how often applied and who gave it.
- **Replay of a boss fight (early test):** top-down playback with class-coloured dots, the boss and its facing, skill areas (amber winding up, red landing; dashed while the size is a guess), a red ring on whoever was hit, the dead crossed out, a timeline of attacks/hits/deaths/staggers/boss health; play/pause, speeds ½×–4×. Positions are the game's own readings (not a regular beat); only your group and bosses are shown, never other players.
- **Sessions and combat analyzer** (one window, movable splitter): every map or instance stay is recorded as its own session, grouped by day with a clock strip. Look at players, load a session into the meter, save it as a file (optionally with rotation, effects and replay) and load files again; optional automatic saving (off by default). A plausibility check compares the counted damage with the boss's lost hit points.
- **Compare:** two or more players side by side from live sessions, loaded files or a public fight on aiondps.com (only the fight is downloaded; local files never leave the PC). The first player is the baseline; skills are ordered by gap; columns for damage, hits, crit, uses, damage per use, cooldown figures (approximate, "~") and effect uptime.
- **Dummy test:** timed damage test on a training dummy (default 2:00, own note). The clock starts at your first hit; runs are kept separately and survive restarts; countdown overlay. *Analyse* puts runs side by side (damage, DPS, iDPS, crit, timeline of skills and effects) and estimates whether a difference is real (95 % range, ignores rotation) and what a level is worth – estimates from few runs.
- **History and statistics:** fights, characters and checklist counters are kept in a local database (older entries thinned after 90 days; nothing uploaded). The Character section shows your instances, boss kills with best DPS, gear score and combat power over time, and – if you allow the lookup – what aiondps.com holds for your character.

## Boss fight

- **Boss cast bar:** the moment a boss starts a skill: name, a bar running down, whom it is aimed at (you in red). **AREA** marks a skill that hit several players; **LETHAL** means the highest hit you took from it is at least your current health. The meter learns each skill and remembers it.
- **Boss HP bar** with fight time and HP check; **target of the target** (boss with picture and name, player with class emblem and name) with an optional healer bar (health, debuffs or buffs).
- **Ludra guide:** names each attack of Eternal Ludra and what to do (Tail, Breath, Stomp, Orbs, Bingo, Pizza, Colors, Acid Rain …; five attacks are still unnamed), with a forecast of the attack before, the current one and the next three (countdown or HP-percent trigger). Only Ludra has a guide; the forecast comes from guide data, the game never announces the next skill. Mechanics of Ketu (Abyssal Forge) are named from a fork and not yet checked against own recordings.
- **Boss enrage:** the timer per boss from the game's own table (most bosses 300 seconds, a few more or less, none for a boss that does not rage, such as Eternal Ludra on Easy); the cast bar changes colour as the enrage phase nears.
- **Voice output:** a chosen Windows voice announces boss casts once each (with or without the skill name, at you, at everyone, lethal), also with the overlay off while AION is in front; per-instance overrides; example sentences to listen to. The audio output device for all sounds is selectable; a *Restart audio* button (Tools → Client → General) re-reads the output devices and plays a chime, so a program restart is not needed when sound stops.
- **PvP alert:** in the Abyss (lower, middle and upper Reshanta) a sound when the first enemy comes into view and a sound when an enemy targets you (both on by default, volume adjustable; a player alerts at most every 10 s, overall at most one sound per 3 s). Audio only, no visual alert.

## Character and planning

- **Character window:** gear with item level (with its bonus, for example 102 (+42)) and enchant (including Amplify above +15), arcana, species knowledge, all skills with levels and the full Daevanion boards; keeps your last login. Skill presets (levels, stigmas, stones) are noticed and kept.
- **Gear calculator (Best in Slot, soul binding):** read-only; per slot (weapons, armor, jewelry) your piece rated S+ to F by origin and rolls, the community-guide priorities (source: wakayashi.gg), the best item for your race/class/slot, the soul-binding lines with the chance of each line at that level (from the game's own weights) and further possible lines, the Philosopher's Stone line, the craft chain to the best item with the mastery needed, and your soulstone/manastone slots. Stone recommendations are not shown yet.
- **Checklist (per character, read from the game at login):** Odyle Energy (basic, charged, bonus, caps), Shugo Festival keys, Dimensional Invasion keys, Nightmare attempts, Daily Dungeon entries, the three Abyss Corridors, the home region's mandatory daily tasks, weekly counters (mandatory and Abyss scrolls bought, Odyle Energy bought in the trade guild, season-mission points, conversions), subscriptions and tickets (Quai membership, Pet Auto-Loot, access-time tickets), Enhance Stones, Kinah, Hidden Cube keys and the **Daeva Pass** (level, XP, week limit, end date). The ten weekly event missions have their own card, and the entry "All characters" shows what every character still has left. "~" marks a value worked out since the last login; warnings for what is lost tomorrow. Resets follow the game clock.
- **Week points planner:** the weekly season-mission points against the reward steps (1,500 / 3,000 / 4,500 / 6,000 / 8,000), the weekly reset countdown and a plan for the time you have (60/120/150/180 minutes or until the reset): finished (collect the reward), plan in order of points per minute, possible but no time, not possible before the reset. Minutes are estimates; it only plans, it does not track missions itself.
- **Main stats (attributes):** the attribute ring with your points, what each attribute and Lord value does (0.1 % per point), all bonuses added up, a stat tab explaining every stat.
- **Stat calculator (beta):** see what a stat change does to your damage before swapping a piece; simple and expert mode; the result is an estimate (the game's damage formula is not published) and is shown as a percentage. *Start recording* writes your stats and the hits of a fight (up to 10 minutes); *Send* uploads it after showing exactly what goes out.
- **Crafting calculator:** mark recipes and how often (per account or per character); it lists, recipe by recipe, which materials are still missing, breaks intermediates down to what you really gather and counts stock from inventory, character storage and account storage; as a page (second screen) or an overlay. Recipes come from the game's own tables.
- **Loot:** what you pick up, by session (a session ends after 30 minutes without a pickup) and map with grade colours, as a page and an overlay (newest first, "hide common").

## Maps and pets

- **Interactive map overlay:** your position, spawn points of the pets you are after, and the gathering spots you switched on (herbs, ores, wood, gems …); only what your faction can use; last known position stays while the game is closed; edge arrows to the nearest pet or gatherable; inside a dungeon or party instance the map switches to that instance (25 maps).
- **Pet settings:** every region of Verteron, Altgard and the Abyss with its pets and your pet level; a *Rare* tab with zoomed map cut-outs for pets with few spawn points and the Kibelisks.
- **Pet tracker:** your pet progress per region (Verteron, Altgard, Abyss), the pet-level overlay, the map with spawn points of the pets you are after, the *Rare* tab and the farm map together track which pets you still miss and where to get them. Pet levels come from your own login.
- **Hidden Cube tracking:** Hidden Cubes can be marked on the interactive map like gathering spots. The game announces a cube only when you are close, so a proximity sound starts then and beeps faster the closer you get; an arrival chime plays when a cube appears and a falling tone when it leaves your range; the map can pop up when a cube appears (and hide again 10 seconds after the last one). The cube sounds stay silent while the character has no Hidden Cube key. The checklist counts the Hidden Cube keys per character, including expired ones.
- **Pet level overlay:** target a monster and a small overlay names its pet, its level and your progress (or "not collected yet"). It reads the target plate from the screen; the image stays in memory and is never saved or sent.
- **Farm map:** works out where to farm your missing pets next (spots where several missing pets stand within 50 m, kept away from guards of the other side and from elite monsters) and draws numbered spots on the game's own map pictures with a list, as images (not live), widget or overlay. Maps: Verteron, Altgard, Lower and Outer Abyss (Eltnen, Morheim and the third level follow with a game patch; instances optional).

## Events and timers

- **Timetable:** an overlay with what is active now and what starts within the next hour (Battlefield, Abyss sieges, Shugo Festival, Beritra Air Raid, Spacetime Rift, executor bosses, Guardian Lord Nahma …); per event a sound (11 to choose from), volume and a reminder some minutes before. Times follow the game server's UTC clock and are shown in the PC's time. Each event can also be read aloud by the chosen Windows voice.
- **World bosses:** switch on a field boss for an overlay and sound the moment it is up; times come from the game server for the current map, other maps after a visit; sound and volume per boss, grouped by region.
- **Announcements and Twitch Drops:** a megaphone button opens NCSOFT's announcements (maintenance, outages, new servers, transfers, compensation) with a coloured label per kind and a filter; a Twitch button appears while an AION 2 Drops campaign runs (rewards, hours to watch, countdown, live streams with Drops). A *New* mark shows what is newer than your last visit.

## Network

- **Network overlay/page:** ping, jitter, traffic, packet loss, stalls and online time, measured from the traffic the PC already receives; values turn from green to red. Switched on, the tool sends one small ping per second (empty echo request) to your router, to 1.1.1.1 and to the game server; off, nothing is sent.
- **Network report:** *Save report* writes the last 15 minutes as a JSON file; *Send report* sends the same to the developer. No IP address and no names; a box lists what is in it before sending.

## Streaming

- **OBS overlay:** a browser source that follows the meter live (current mode, players with class icon and bars, boss health; `?scale=` and `?rows=`). Works with two PCs in your own network (never reachable from the internet; random key, GET only, loads nothing from elsewhere). Player names are off by default.

## Looks and settings

- **11 themes:** Abyss (default), Light, Midnight, Elyos, Asmodians, High contrast, Emerald, Amethyst, Graphite, Northern Lights, Sandstone; the settings window follows the theme.
- **Design editor:** live preview (main window, overlay, boss HP bar, target of the target); colours for background, title bar, blocks, UI, switches, PvE/PvP toggle, text, base font size; one colour for all bars or one per class; export and import of design files.
- **Hotkey overlay:** a list of your hotkeys over the game (off by default).
- **Settings survive a crash** (the file is written in one go; a copy of the last start is restored if it is damaged). *Reset all settings* asks twice and can be undone for 30 seconds; upload and privacy choices, the update check and your character stay.
- **Feedback window:** problem or improvement with optional e-mail and an optional encrypted recording (last 16 MB of traffic, only the developer can read it); the message becomes a public issue, e-mail and recording are never published.

## Hotkeys

System-wide, changeable under Tools → Client → Hotkeys (needs Ctrl, Alt, Shift or Win). Six exist (a seventh, the upload of the network report, only while sharing it is switched on):

| Default | Action |
|---|---|
| Ctrl+Alt+D | Overlay designer |
| Ctrl+Alt+F12 | Overlays shown / hidden (like hiding the HUD in the game) |
| Ctrl+Alt+P | Pause / resume |
| Ctrl+Alt+X | Clear the session |
| Ctrl+Alt+U | Upload boss damage |
| Ctrl+Alt+C | Copy the damage ranking (follows the mode) |

## Uploads and privacy

- **Everything is opt-in and off by default.** Boss fights are uploaded on click (button or Ctrl+Alt+U) – boss, participants, damage, healing, damage taken, skills; automatic upload is available but off. Your own character profile (name, class, level, gear, skills, Daevanion, legion, server, ranks, titles, pets, wings, attributes, skill presets, Odyle energy, a hash of your account key) can be uploaded after login; profiles of other players only with a second separate switch. Nothing leaves the PC otherwise except the requests listed in https://aiondps.com/privacy.
- **Updates:** the app asks GitHub for a newer release at start and every five minutes, downloads in the background and swaps in at the next start; no installer, no UAC prompt; can be switched off. An old version keeps uploading for 72 hours after its successor, then must update.
- **Install:** Npcap driver first, then the installer from the latest GitHub release (no administrator rights, no .NET needed); the app itself asks for administrator rights at each start because capture and overlays need them.

## Website

- **Boss leaderboards** per instance and boss: best group iDPS, per-class rankings, kill times, class statistics, single fights and run comparisons, player and participant pages, player profiles (gear, skills, Daevanion, if uploaded), player search.
- **World boss** leaderboards, **legions** with their members per server, **statistics** (fights, players, classes), **server status** (login and game servers, announced maintenance), **NCSOFT announcements**, **patch notes**, **Twitch Drops** campaigns.
- **Guide, comparison with other meters, how it works, download (checksum, FAQ), changelog, privacy, terms, feedback, features** – all in 10 languages.
- Machine-readable: https://aiondps.com/llms.txt (index), https://aiondps.com/llms-full.txt (this list), sitemap, `/.well-known/security.txt`.
