using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.Combat.Sources;
using AionDPS.Data;
using AionDPS.History;
using AionDPS.Update;
using AionDPS.Upload;
using VelopackUpdateInfo = Velopack.UpdateInfo;

namespace AionDPS.Ui;

/// <summary>Moved out of the main window: Rows.</summary>
internal sealed class MeterRowsService
{
    private readonly AppCore _h;

    public MeterRowsService(AppCore host) => _h = host;

    internal readonly LiveMeterHeader MeterHeader = new();

    internal IReadOnlyList<DamageEvent> _lastShownHits = Array.Empty<DamageEvent>();

    internal HpCheckResult? _lastHpCheck;

    internal string _ownSort = "Damage";

    internal string _ownModeName = "";

    internal DataTemplate? _chipTemplate;

    // The deaths of the rows shown in taken mode.
    internal readonly Dictionary<int, List<Death>> _deathsById = new();

    // The span the taken rows cover, for a player's details in that mode.
    internal (DateTime Start, DateTime End)? _takenSpan;

    internal string _protocolBreakShown = "";

    /// <summary>A monster's name from the NPC table, for the targets in the lists and the details windows.</summary>
    internal string? MonsterName(int objectId) => (_h._source?.Entities as Aion2.Aion2EntityDirectory)?.MonsterNameFor(objectId);

    /// <summary>The local player is in the 10 against 10 arena (live; a stored session has no zone to tell).</summary>
    internal bool InTenVsTen => !_h._historyMode && Aion2.Protocol.Aion2Zones.IsEqualizedArena(_h._lastZoneSeen);

    /// <summary>The mode of the look "Own" in use: the one the settings name, else the first, null while none is made.</summary>
    internal static OwnMode? OwnModeIn(MeterSettings settings) => settings.OwnModes.FirstOrDefault(m => m.Id == settings.OwnModeId) ?? settings.OwnModes.FirstOrDefault();

    /// <summary>The note in the status row when a game patch silenced a kind of fight data (see <see cref="Aion2.Capture.ProtocolHealth"/>).</summary>
    internal void UpdateProtocolBreak()
    {
        var flagged = Aion2.Capture.ProtocolHealth.Flagged;
        string key = string.Join(",", flagged);
        if (key == _protocolBreakShown)
        {
            return;
        }

        _protocolBreakShown = key;
        if (flagged.Count == 0)
        {
            return;
        }

        var loc = LocalizationManager.Instance;
    }

    /// <summary>What the grid does with one batch of the source it shows: kills and avoids, boss tracking, the automatic reset
    /// between fights, then the events themselves.</summary>
    internal void ApplyBatch(CombatBatch batch)
    {
        _h._avoids.AddRange(batch.Avoids);
        _h._kills.AddRange(batch.Kills);
        // The automatic boss upload follows the boss's hit points (NoteDefeatedBosses), as it always did: the kills the stream now delivers are for the log, and
        // queueing a boss from them would move the moment of the upload.
        IReadOnlyList<DamageEvent> events = batch.Damage;
        _h.Uploads.NoteBossActivity(events);
        _h.Uploads.NoteDefeatedBosses();

        if (events.Count > 0 || batch.Avoids.Count > 0 || batch.Kills.Count > 0)
        {
            if (events.Count > 0)
            {
                _h._aggregator.IngestEvents(events);
            }

            _h.RefreshRows();
        }
    }

    /// <summary>What the server said about a target's hit points between two moments, kept with the session for the plausibility check.</summary>
    internal TargetHp? HitPointsOfTarget(int id, DateTime from, DateTime to)
    {
        if (_h._liveSource?.Entities is not Aion2EntityDirectory directory)
        {
            return null;
        }

        IReadOnlyList<HpSample> samples = directory.HitPoints.SamplesAround(id, from, to);
        return samples.Count < 2 ? null : new TargetHp(directory.HitPoints.HighestSeen(id) ?? 0, samples, directory.HitPoints.ResetsOf(id));
    }

    /// <summary>The name the packet stream gave the object (player name, boss name from its NPC id,
    /// or "Class #id" until a player's name arrives); its hex id when nothing is known.</summary>
    internal string ResolveDisplayName(int objectId) =>
        _h._source?.Entities.NameFor(objectId) ?? MonsterName(objectId) ?? $"0x{objectId:X8}";

    internal List<DamageEvent> ShownFightHits(IEnumerable<DamageEvent> damage, int targetId, DateTime? from, DateTime? to)
    {
        var directory = _h._source?.Entities as Aion2.Aion2EntityDirectory;
        return BossFight.ShownHits(damage, targetId, from, to,
            id => directory?.BossNpcIdOf(id) is not null,
            id => directory?.IsKnownMonster(id) == true);
    }

    /// <summary>The shown hits that landed on the selected target itself (the boss without its
    /// adds) - what its hit points are held against.</summary>
    internal IReadOnlyList<DamageEvent> OnSelectedTarget(IReadOnlyList<DamageEvent> shown) =>
        _h._selectedTargetId is int id ? shown.Where(ev => ev.TargetObjectId == id).ToList() : shown;

    /// <summary>The players announced for the arena, so that all twenty have a row from the start, before they have hit anyone.</summary>
    internal IEnumerable<int> ArenaRosterIds()
    {
        if (!InTenVsTen || _h._source?.Entities is not Aion2.Aion2EntityDirectory directory)
        {
            return Enumerable.Empty<int>();
        }

        var ids = directory.EqualizedArenaPlayerIds().ToList();
        if (directory.LocalPlayerId > 0)
        {
            ids.Add(directory.LocalPlayerId);
        }

        return ids;
    }

    /// <summary>"Red" or "Blue" for a player of the 10 against 10 arena, as the game's own team colour names him; empty outside it or while the game has not named the teams.</summary>
    internal string TeamSideOf(int id)
    {
        if (!InTenVsTen || _h._source?.Entities is not Aion2.Aion2EntityDirectory directory)
        {
            return "";
        }

        return directory.ArenaTeamOf(ResolveDisplayName(id)) ?? "";
    }

    /// <summary>A target's heals on itself between two moments - a boss healing itself by the hits it
    /// takes (see Aion2FrameDecoder.DecodeVarintDot), which the HP check has to know about.</summary>
    /// <summary>The HP check for the boss's latest fight: the damage since the last pause of half a minute, against the hit points it lost.</summary>
    internal HpCheckResult? BossHpCheck(int bossId)
    {
        if (_h._source?.Entities is not Aion2.Aion2EntityDirectory directory)
        {
            return null;
        }

        var run = new List<DamageEvent>();
        DateTime? earlier = null;
        foreach (DamageEvent ev in _h._aggregator.Events.Where(e => !e.IsHeal && e.TargetObjectId == bossId).OrderByDescending(e => e.Timestamp))
        {
            if (earlier is DateTime e2 && (e2 - ev.Timestamp).TotalSeconds > 30)
            {
                break;
            }

            run.Add(ev);
            earlier = ev.Timestamp;
        }

        if (run.Count == 0)
        {
            return null;
        }

        DateTime start = run.Min(h => h.Timestamp), end = run.Max(h => h.Timestamp);
        var readings = directory.HitPoints.SamplesAround(bossId, start, end).Select(s => (s.At, s.Hp)).ToList();
        return readings.Count == 0 ? null : HpCheck.Evaluate(readings, run.Concat(OwnHeals(bossId, start, end)).ToList(), directory.HitPoints.HighestSeen(bossId) ?? 0);
    }

    internal IEnumerable<DamageEvent> OwnHeals(int targetId, DateTime start, DateTime end) =>
        _h._aggregator.Events.Where(ev => ev.IsHeal && ev.SourceObjectId == targetId && ev.TargetObjectId == targetId
            && ev.Timestamp >= start && ev.Timestamp <= end);

    /// <summary>
    /// The status row's guard against wrong totals: for the selected target (one run of it), the
    /// damage counted held against the hit points the server says it lost - see
    /// <see cref="HpCheck"/>. Shown only where the source reports hit points (Aion 2) and a target
    /// is selected; a mismatch is spelled out in the warning colour rather than left for the
    /// numbers above it to be trusted.
    /// </summary>
    internal void UpdateHpCheck(IReadOnlyList<DamageEvent> targetHits)
    {
        HpCheckResult? check = null;
        if (_h._selectedTargetId is int targetId && targetHits.Count > 0
            && _h._source?.Entities is Aion2.Aion2EntityDirectory directory && !directory.IsKnownPlayer(targetId))
        {
            DateTime start = targetHits.Min(h => h.Timestamp);
            DateTime end = targetHits.Max(h => h.Timestamp);
            var readings = directory.HitPoints.SamplesAround(targetId, start, end).Select(s => (s.At, s.Hp)).ToList();
            check = HpCheck.Evaluate(readings, targetHits.Concat(OwnHeals(targetId, start, end)).ToList(), directory.HitPoints.HighestSeen(targetId) ?? 0);
        }

        _lastHpCheck = check;
    }

    /// <summary>The compact overlay's foot line in the 10 against 10 arena: what each side did together.</summary>
    internal void UpdateTeamSums()
    {
        bool show = InTenVsTen && _h._rows.Any(r => r.TeamSide.Length > 0);
        if (!show)
        {
            return;
        }

        var strings = LocalizationManager.Instance;
        string? ownTeam = (_h._source?.Entities as Aion2.Aion2EntityDirectory) is { } directory && directory.LocalCharacter?.Name is string me ? directory.ArenaTeamOf(me) : null;
    }

    /// <summary>What the rows are ranked by: the damage, in the look "Own" what the mode in use says.</summary>
    internal double RankValue(PlayerRow r) => !_h._ownLook ? r.Damage : _ownSort switch
    {
        "Dps" => r.Dps ?? 0,
        "Healing" => r.Healing,
        "Taken" => r.DamageTaken,
        "Power" => r.CombatPower ?? 0,
        _ => r.Damage,
    };

    /// <summary>Puts the look "Own" (its row template, template text, sorting) in use or takes it out again.</summary>
    internal void ApplyOwnLook(MeterSettings settings)
    {
        _chipTemplate ??= MeterRowTemplates.Chip;
        OwnMode? mode = _h._ownLook ? OwnModeIn(settings) : null;
        _ownSort = mode?.SortBy ?? "Damage";
        _ownModeName = mode?.Name ?? "";
        OwnRowView.Use(mode?.Template, settings.OwnShareBars, mode?.RightBlock == true);

        if (_h._playersView is not null)
        {
            string property = _h._ownLook ? OverlayTemplate.SortProperty(_ownSort) : nameof(PlayerRow.Damage);
            _h._playersView.SortDescriptions.Clear();
            _h._playersView.SortDescriptions.Add(new SortDescription(property, ListSortDirection.Descending));
            _h._playersView.LiveSortingProperties.Clear();
            _h._playersView.LiveSortingProperties.Add(property);
        }
    }

    /// <summary>The look "Own": the next mode of the player, round and round (the mode hotkey and the mode button of the overlay).</summary>
    internal void NextOwnMode()
    {
        MeterSettings settings = MeterSettings.Load();
        if (settings.OwnModes.Count < 2)
        {
            return;
        }

        int at = settings.OwnModes.FindIndex(m => m.Id == (OwnModeIn(settings)?.Id ?? ""));
        settings.OwnModeId = settings.OwnModes[(at + 1) % settings.OwnModes.Count].Id;
        if (!AppCore.Headless)
        {
            settings.Save();
        }

        ApplyOwnLook(settings);
        _h.RefreshRows();
        WidgetKind.RaiseMeterModeChanged();
    }

    internal void RankRows()
    {
        // Live sorting alone left the list in the previous mode's order after a switch (PVE -> PVP kept the
        // PVE ranking); sorting explicitly here covers every mode, since each refresh ends in RankRows.
        _h._playersView?.Refresh();
        long shownTotal = _h._rows.Sum(r => r.Damage);
        // In Taken mode the bar is drawn to the damage that got through, behind it a blue one to the absorbed
        // damage on top; both scale to the biggest of the two together.
        long shownMax = _h._rows.Count > 0 ? _h._rows.Max(r => r.Damage + (_h._takenMode ? r.Absorbed : 0)) : 0;
        // The share is taken of the boss's whole hit points when a boss is chosen (a minimum share of it is needed to
        // be allowed to loot); outside a boss fight no share is shown.
        bool bossFight = !_h._takenMode && !_h._healMode && _h._selectedTargetId is int shareTarget && _h.Uploads.BossNpcIdOf(shareTarget) is not null && _h.Uploads.BossMaxHpOf(shareTarget) is > 0;
        long shareBase = bossFight ? _h.Uploads.BossMaxHpOf(_h._selectedTargetId!.Value)!.Value : shownTotal;
        int rank = 0;
        foreach (PlayerRow row in _h._rows.OrderByDescending(RankValue))
        {
            row.Rank = ++rank;
            row.ShareVisible = bossFight;
            row.SharePercent = shareBase > 0 ? 100.0 * row.Damage / shareBase : 0;
            row.FillPercent = shownMax > 0 ? 100.0 * row.Damage / shownMax : 0;
            row.AbsorbedFillPercent = _h._takenMode && shownMax > 0 && row.Absorbed > 0 ? 100.0 * (row.Damage + row.Absorbed) / shownMax : 0;
        }

        UpdateTeamSums();
    }

    /// <summary>
    /// Heal mode: one row per healer with the healing done over the fight on screen (the shown
    /// damage's time span) and HPS over that span. Heals on summoned spirits are left out: a
    /// spirit's spawn arrives as a 100,000 "heal" on itself, and topping up a spirit is not healing
    /// the group.
    /// </summary>
    internal void RefreshHealRows((DateTime Start, DateTime End)? span)
    {
        var directory = _h._source?.Entities as Aion2.Aion2EntityDirectory;
        var heals = HealsInSpan(span);
        double? spanSeconds = span is (DateTime a, DateTime b) && b > a ? (b - a).TotalSeconds : null;
        var deathCounts = DeathCounts(span);
        ActivityMeter activity = ActivityOf(span, null);

        var sourceIds = heals.Select(ev => ev.SourceObjectId).Distinct().ToList();
        foreach (int staleId in _h._rowsByObjectId.Keys.Except(sourceIds).ToList())
        {
            _h._rows.Remove(_h._rowsByObjectId[staleId]);
            _h._rowsByObjectId.Remove(staleId);
        }

        foreach (int sourceId in sourceIds)
        {
            if (!_h._rowsByObjectId.TryGetValue(sourceId, out var row))
            {
                row = new PlayerRow(sourceId);
                _h._rowsByObjectId[sourceId] = row;
                _h._rows.Add(row);
            }

            ApplyIdentity(row, sourceId);
            var mine = heals.Where(ev => ev.SourceObjectId == sourceId).ToList();
            row.IsEstimated = false;
            row.Damage = mine.Sum(ev => ev.Amount);
            double seconds = spanSeconds ?? (mine.Max(ev => ev.Timestamp) - mine.Min(ev => ev.Timestamp)).TotalSeconds;
            row.Dps = seconds > 0 ? row.Damage / seconds : null;
            row.DamageTaken = 0;
            row.Absorbed = 0;
            row.AllMode = false;
            row.AllCompact = false;
            row.Healing = 0;
            row.Deaths = deathCounts.GetValueOrDefault(sourceId);
            row.ActivePercent = activity.ActivePercentOf(sourceId);
            row.ShowShareBar = _h._showShareBars;
            row.ShowDamageTaken = false;
            row.Faction = directory?.FactionOf(sourceId) ?? "";
        }
    }

    /// <summary>The deaths of each player inside a span, from the log the hit points feed (the one the upload tells the website's timelines from).</summary>
    internal Dictionary<int, int> DeathCounts((DateTime Start, DateTime End)? span)
    {
        if ((_h._liveSource?.Entities ?? _h._source?.Entities) is not Aion2.Aion2EntityDirectory directory || span is not (DateTime from, DateTime to))
        {
            return new Dictionary<int, int>();
        }

        // a little past the last hit: the blow that kills the last one standing is the last hit
        return directory.Combat.DeathsIn(from, to.AddSeconds(5), directory.IsKnownPlayer)
            .GroupBy(d => d.Entity).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>When each player was active (hits and heals) over the fight on screen: the running index, or a count of the events given when the list is
    /// not taken from the index (a boss picked: only the hits on it, plus the heals).</summary>
    internal ActivityMeter ActivityOf((DateTime Start, DateTime End)? span, IEnumerable<DamageEvent>? hits)
    {
        if (hits is null && !_h.ForceFullRefresh)
        {
            return _h._index.Activity;
        }

        var meter = new ActivityMeter();
        if (hits is not null)
        {
            foreach (DamageEvent hit in hits)
            {
                meter.Add(hit.SourceObjectId, hit.Timestamp);
            }

            foreach (DamageEvent heal in HealsInSpan(span))
            {
                meter.Add(heal.SourceObjectId, heal.Timestamp);
            }
        }
        else
        {
            foreach (DamageEvent ev in _h._aggregator.Events)
            {
                if (span is not (DateTime from, DateTime to) || (ev.Timestamp >= from && ev.Timestamp <= to))
                {
                    meter.Add(ev.SourceObjectId, ev.Timestamp);
                }
            }
        }

        return meter;
    }

    /// <summary>The heals by players inside a span, without those on summoned spirits (see <see cref="RefreshHealRows"/>).</summary>
    internal List<DamageEvent> HealsInSpan((DateTime Start, DateTime End)? span)
    {
        var directory = _h._source?.Entities as Aion2.Aion2EntityDirectory;
        // The index keeps the heals apart (RefreshRows has just taken in the new events): the damage hits, most of the list, are not walked.
        return (_h.ForceFullRefresh ? _h._aggregator.Events : _h._index.Heals)
            .Where(ev => ev.IsHeal && IsPlayerName(ev.SourceObjectId)
                && directory?.SummonOwnerOf(ev.TargetObjectId) is null
                && (span is not (DateTime from, DateTime to) || (ev.Timestamp >= from && ev.Timestamp <= to)))
            .ToList();
    }

    /// <summary>The hostile hits players took inside a span: from a monster, not from a player (a
    /// Sorcerer's Absorb Essence costs their own hit points; PvP has its own mode).</summary>
    internal List<DamageEvent> HostileHitsTaken((DateTime Start, DateTime End)? span) =>
        _h._aggregator.Events
            .Where(ev => !ev.IsHeal && IsPlayerName(ev.TargetObjectId) && !IsPlayerName(ev.SourceObjectId)
                && (span is not (DateTime from, DateTime to) || (ev.Timestamp >= from && ev.Timestamp <= to)))
            .ToList();

    /// <summary>
    /// Taken mode: one row per player with the damage monsters dealt them over the fight on screen,
    /// per second of it, and their deaths there (see <see cref="Deaths"/>).
    /// </summary>
    internal void RefreshTakenRows((DateTime Start, DateTime End)? span)
    {
        var directory = _h._source?.Entities as Aion2.Aion2EntityDirectory;
        var hits = HostileHitsTaken(span);
        // What the group shields absorbed from monsters in that span (see ShieldSkills.IsAbsorb).
        var absorbs = _h._aggregator.Shields
            .Where(ev => ShieldSkills.IsAbsorb(ev) && IsPlayerName(ev.TargetObjectId) && !IsPlayerName(ev.SourceObjectId)
                && (span is not (DateTime from, DateTime to) || (ev.Timestamp >= from && ev.Timestamp <= to)))
            .ToList();
        double? spanSeconds = span is (DateTime a, DateTime b) && b > a ? (b - a).TotalSeconds : null;

        var targetIds = hits.Select(ev => ev.TargetObjectId).Distinct().ToList();
        foreach (int staleId in _h._rowsByObjectId.Keys.Except(targetIds).ToList())
        {
            _h._rows.Remove(_h._rowsByObjectId[staleId]);
            _h._rowsByObjectId.Remove(staleId);
        }

        _deathsById.Clear();
        _takenSpan = span;
        ActivityMeter takenActivity = ActivityOf(span, null);
        foreach (int targetId in targetIds)
        {
            if (!_h._rowsByObjectId.TryGetValue(targetId, out var row))
            {
                row = new PlayerRow(targetId);
                _h._rowsByObjectId[targetId] = row;
                _h._rows.Add(row);
            }

            ApplyIdentity(row, targetId);
            var mine = hits.Where(ev => ev.TargetObjectId == targetId).ToList();
            row.IsEstimated = false;
            row.Damage = mine.Sum(ev => ev.Amount);
            row.Absorbed = absorbs.Where(ev => ev.TargetObjectId == targetId).Sum(ev => ev.Amount);
            double seconds = spanSeconds ?? (mine.Max(ev => ev.Timestamp) - mine.Min(ev => ev.Timestamp)).TotalSeconds;
            row.Dps = seconds > 0 ? row.Damage / seconds : null;

            var readings = directory is null || span is not (DateTime from, DateTime to)
                ? new List<(DateTime, long)>()
                : directory.HitPoints.SamplesAround(targetId, from, to + Deaths.BlowWindow).Select(s => (s.At, s.Hp)).ToList();
            var credits = directory is null || span is not (DateTime creditFrom, DateTime creditTo)
                ? null
                : directory.HitPoints.KillCreditsBetween(targetId, creditFrom, creditTo + Deaths.BlowWindow);
            var deaths = Deaths.Find(targetId, readings, mine, credits);
            _deathsById[targetId] = deaths;
            row.Deaths = deaths.Count;
            row.ActivePercent = takenActivity.ActivePercentOf(targetId);
            row.DamageTaken = 0;
            row.Absorbed = 0;
            row.AllMode = false;
            row.AllCompact = false;
            row.Healing = 0;
            row.ShowShareBar = _h._showShareBars;
            row.ShowDamageTaken = false;
            row.Faction = directory?.FactionOf(targetId) ?? "";
        }
    }

    /// <summary>A player is an object the meter has seen casting a class skill or whose "appeared"
    /// frame it read; everything else is an NPC (shown by its hex id or boss name).</summary>
    internal bool IsPlayerName(int id) =>
        _h._source?.Entities is Aion2.Aion2EntityDirectory entities && entities.IsKnownPlayer(id)
        // a stored session or fight runs on a replay source that knows no players: the identities it came with (name and class are only known for players) tell instead, so its PvP view (the arena) is not empty
        || (_h._historyMode && _h._playerIdentities.ContainsKey(id));

    /// <summary>Sets Name/ClassName/Level for one row: from the stored identity when a past fight is
    /// shown, else from the packet stream - the name and class the directory has learned for the id.</summary>
    internal int? CombatPowerOf(string name, int objectId) =>
        (_h._source?.Entities as Aion2EntityDirectory)?.CombatPowerOfName(name, objectId);

    internal void ApplyIdentity(PlayerRow row, int sourceId)
    {
        row.TeamSide = TeamSideOf(sourceId);
        row.ShowCombatPower = _h._showCombatPower;
        if (_h._playerIdentities.TryGetValue(sourceId, out var identity))
        {
            row.Name = identity.Name;
            row.ClassName = identity.ClassName;
            row.Level = identity.Level;
            row.CombatPower = CombatPowerOf(identity.Name, sourceId);
            return;
        }

        row.Name = ResolveDisplayName(sourceId);
        row.ClassName = ResolveClassName(sourceId);
        row.CombatPower = CombatPowerOf(row.Name, sourceId);
    }

    /// <summary>The class an object has been seen casting a skill of (skill id prefix), keyed by the
    /// object id - not by name, which changes once the real name is learned ("Gladiator #331" ->
    /// "Aahz") and used to drop the class icon along with it. "?" while unknown.</summary>
    internal string ResolveClassName(int sourceId) =>
        (_h._source?.Entities as Aion2EntityDirectory)?.ClassOf(sourceId) ?? "?";

    /// <summary>What the "player appeared" frame told of a player (level, item level, combat power, worn pieces); null for yourself and for players it never told of.</summary>
    internal PlayerSeenInfo? SeenInfoOf(PlayerRow row)
    {
        if (_h._source?.Entities is not Aion2.Aion2EntityDirectory directory || directory.SeenProfileOf(row.ObjectId) is not { } seen)
        {
            return null;
        }

        bool equalized = directory.MetInEqualizedArena(row.Name) || seen.CombatPower == 397228;
        return new PlayerSeenInfo(seen.Level, seen.ItemLevel, equalized ? null : seen.CombatPower, seen.Worn ?? Array.Empty<Aion2.Aion2WornItem>(), equalized, directory.ServerIdOf(row.ObjectId) ?? 0);
    }

    /// <summary>The compact overlay's header: the target shown (or "All targets"), how long the
    /// fight has run, and whether the capture is running.</summary>
    internal void UpdateCompactOverlay(IReadOnlyList<DamageEvent> shownHits, (int Count, DateTime First, DateTime Last)? summary = null)
    {
        // also without the compact overlay: the live meter widget reads these texts
        MeterHeader.Target.Text = _h._selectedTargetId is int targetId ? ResolveDisplayName(targetId)
            : LocalizationManager.Instance["Main.FilterAllTargets"];
        var strings = LocalizationManager.Instance;
        MeterHeader.Instance.Text = Aion2.Protocol.Aion2Zones.NameOf(_h._lastZoneSeen, strings.Language) ?? "";
        MeterHeader.Mode.Text = _h._ownLook ? _ownModeName : strings[_h._healMode ? "Main.Overlay.ModeHeal" : _h._takenMode ? "Main.Overlay.ModeTaken" : _h._allMode ? "Main.Overlay.ModeAll" : _h._allCompactMode ? "Main.Overlay.ModeAllCompact" : "Main.Overlay.ModeDamage"];
        // with a target chosen (a boss fight) the rate is the damage over the target's fight, the same window for everyone: the iDPS
        MeterHeader.Rate.Text = _h._allMode ? strings["Main.Overlay.ColDamage"] : _h._healMode ? "HPS" : _h._takenMode ? "DTPS" : _h._selectedTargetId is not null ? "iDPS" : "DPS";
        MeterHeader.Share.Text = _h._allMode ? strings["Main.Overlay.ColHeal"] : "%";
        MeterHeader.Total.Text = _h._allMode ? strings["Main.Overlay.ColTaken"] : strings["Main.Overlay.ColTotal"];
        bool capturing = (_h._source as Aion2.Aion2PacketCombatSource)?.ServerFingerprint is not null;
        MeterHeader.Time.Text = summary is { Count: > 1 } sum ? (sum.Last - sum.First).ToString(@"m\:ss")
            : summary is null && shownHits.Count > 1 ? (shownHits.Max(h => h.Timestamp) - shownHits.Min(h => h.Timestamp)).ToString(@"m\:ss")
            : "";
        _lastShownHits = shownHits;
    }

    /// <summary>
    /// The hits shown for the selected target and run: for a boss, the boss and its adds over the
    /// boss fight (see <see cref="BossFight.ShownHits"/>); for anything else, that target alone.
    /// </summary>
    internal List<DamageEvent> ShownFightHits(IEnumerable<DamageEvent> damage, int targetId) => ShownFightHits(damage, targetId, _h._selectedRunWindowStart, _h._selectedRunWindowEnd);
}
