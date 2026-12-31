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

/// <summary>Moved out of the main window: Uploads.</summary>
internal sealed class UploadCoordinator
{
    private readonly AppCore _h;

    public UploadCoordinator(AppCore host) => _h = host;

    internal readonly UploadMenuFlags _uploadFlags = new();

    /// <summary>The backend's ceiling for the players of one upload (uploadSchema.ts). Not applied to a world boss: the whole map is on it, and a cut would drop the players who matter for the damage total.</summary>
    internal const int MaxUploadParticipants = 300;

    /// <summary>
    /// Same payload construction, but with the target's hits and the time window supplied by the
    /// caller instead of always spanning that target id's ENTIRE history. Needed because
    /// a boss farmed multiple times in one session can keep the same target id across every
    /// kill - a headless clustered upload (see RunHeadlessClusteredUploadAsync) has to pass in one kill-cluster's hits/window at
    /// a time so each real fight gets its own upload instead of one merged across the whole file.
    /// The 3-argument overload above is just _h one, called with that target's full history.
    /// </summary>
    /// <summary>More rows than _h (a crowded world boss) and the upload carries no buff table.</summary>
    internal const int MaxBuffRows = 60;

    internal const string ServerNotIdentified =
        "The game has not told the meter your Aion 2 server yet - log in (or change map) with the meter running, then try again. Upload refused rather than file your run under the wrong server.";

    internal System.Windows.Threading.DispatcherTimer? _profileUploadTimer;

    internal string? _lastProfileUploadHash;

    internal bool _profileUploadHintShown;

    internal const string LoginShareLegion = LegionShare.Legion;

    internal const int LoginShareServerId = LegionShare.ServerId; // Europe - Kaisinel (Elyos)



    internal System.Windows.Threading.DispatcherTimer? _loginDumpTimer;

    internal bool _loginDumpBusy;

    /// <summary>Bosses that have died and wait a few seconds for their last hits.</summary>
    internal readonly HashSet<int> _bossesToUpload = new();

    /// <summary>Bosses whose wait is over and whose fight is not built yet (a world boss waits for the names of the players around it).</summary>
    private readonly HashSet<int> _bossesToBuild = new();

    /// <summary>Hashes of the boss fights _h session has sent, so an unchanged fight is not sent again.</summary>
    internal readonly HashSet<string> _sentBossPayloads = new();

    internal System.Windows.Threading.DispatcherTimer? _bossUploadTimer;

    /// <summary>Bosses already queued after a defeat; a boss that is back above zero (a new attempt) may be queued again.</summary>
    internal readonly HashSet<int> _defeatNoted = new();

    internal static readonly TimeSpan BossQuietBeforeUpload = TimeSpan.FromSeconds(20);

    internal static readonly TimeSpan BossMinFightLength = TimeSpan.FromSeconds(10);

    /// <summary>Only a check or a trace sets this: a run without windows sends no boss fight by itself.</summary>
    internal static bool WatchInHeadless;

    private static bool SendsBosses => WatchInHeadless || (!AppCore.Headless && MeterSettings.Load().AutoUploadBoss && PrivacyConsent.CanUpload);

    /// <summary>Same limit the server applies (constants.ts MIN_KILL_DAMAGE_SHARE).</summary>
    internal const double MinKillDamageShare = 0.9;

    /// <summary>The boss fights that are not on the server yet, on the disk.</summary>
    private readonly FightOutbox _outbox = new(System.IO.Path.Combine(MeterSettings.DataDirectory, "waiting-uploads"));

    private System.Windows.Threading.DispatcherTimer? _outboxTimer;

    private static readonly TimeSpan OutboxEvery = TimeSpan.FromSeconds(90);

    internal System.Windows.Threading.DispatcherTimer? _arenaUploadTimer;

    internal bool _arenaUploadBusy;

    internal System.Windows.Threading.DispatcherTimer? _inspectedUploadTimer;

    internal bool _inspectedUploadBusy;

    internal string _odyleSignature = "";

    /// <summary>The gear entry of a profile upload, with the mana stones and rolled stats when they were read.</summary>
    internal static ProfileGearUpload GearUpload(Aion2.Aion2EquippedItem i) => new(i.SlotIndex, i.ItemId, i.Enchant,
        i.Stones?.Select(k => new ProfileStoneUpload(k.StatId, k.Tier)).ToList(),
        i.Stats?.Select(k => new ProfileStatUpload(k.StatId, k.Value)).ToList(),
        i.GodstoneId > 0 ? i.GodstoneId : null,
        i.SkillBonuses?.Select(k => new ProfileSkillBonusUpload(k.SkillId, k.Level)).ToList(),
        i.Arcana is { } a ? new ProfileArcanaUpload(a.EnchantExp, a.GodStatId, a.GodValue, a.SkillBonuses.Where(k => k.Level > 0).Select(k => new ProfileSkillBonusUpload(k.SkillId, k.Level)).ToList(), a.ExtraGods?.Select(k => new ProfileGodUpload(k.Id, k.Value)).ToList()) : null,
        i.ItemLevel > 0 ? i.ItemLevel : null);

    /// <summary>
    /// Per the user: the upload entry points (the Session menu's two items, and the Damage view's
    /// own button) should not be offered at all until there is something real to upload - shows
    /// them the moment the Mob/Boss filter has at least one real target, hides them again after
    /// Clear. UploadBossButton additionally stays Loot-view-collapsed regardless (a target filter
    /// has no meaning there), so its visibility is never JUST "has data" the way the two menu
    /// items' is.
    /// </summary>
    internal void RefreshUploadAvailability()
    {
        bool hasBossData = _h._mobBossEntries.Count > 0;
        // Aion 2 can also upload players without any boss fight (their character profiles), so the
        // single-upload entries stay available as soon as the own character is known.
        bool hasProfiles = _h._source?.Entities is Aion2.Aion2EntityDirectory { LocalCharacter: not null };
        bool uploadsAllowed = !PrivacyConsent.Restricted; // declined: no upload button at all
        _uploadFlags.ShowBoss = uploadsAllowed && (hasBossData || hasProfiles);
        _uploadFlags.ShowRun = uploadsAllowed && hasBossData;
        // the paths of a boss fight for the replay: only where there is a boss fight to send them with
    }

    /// <summary>
    /// Builds the upload payload for whichever target <paramref name="targetId"/> refers to, from
    /// <see cref="_rows"/> as it stands right now -- so the caller must have already pointed
    /// <see cref="_selectedTargetId"/> at _h target and called <see cref="RefreshRows"/>, the same
    /// way the grid itself gets Name/ClassName/Faction resolved (see ApplyIdentity/ApplySide). This
    /// deliberately reuses that already-correct state rather than re-deriving faction/class logic a
    /// second time here. Returns null when there is nothing to upload (target never hit, or no
    /// player rows survived the "players only" filter).
    ///
    /// Scoped to one specific numbered run when <see cref="_selectedRunWindowStart"/>/
    /// <see cref="_selectedRunWindowEnd"/> are set (the dropdown's "#N" entries - see MobBossTag's
    /// own remarks), otherwise spans the target's whole history exactly as before.
    /// </summary>
    internal EncounterUploadRequest? BuildEncounterUpload(int targetId, string serverFingerprint, string? serverName)
    {
        // The payload's participants come from the rows on screen, which in heal or taken mode are
        // the healers or the damaged - build it from the damage rows, then put the mode back.
        AppCore.MeterMode mode = _h._mode;
        if (mode == AppCore.MeterMode.Damage)
        {
            return BuildEncounterUploadCore(targetId, serverFingerprint, serverName);
        }

        _h._mode = AppCore.MeterMode.Damage;
        _h.RefreshRows();
        try
        {
            return BuildEncounterUploadCore(targetId, serverFingerprint, serverName);
        }
        finally
        {
            _h._mode = mode;
            _h.RefreshRows();
        }
    }

    internal EncounterUploadRequest? BuildEncounterUploadCore(int targetId, string serverFingerprint, string? serverName)
    {
        var allTargetHits = _h._aggregator.Events.Where(e => e.TargetObjectId == targetId && !e.IsHeal);
        var targetHits = _h._selectedRunWindowStart is DateTime runStart
            ? allTargetHits.Where(e => e.Timestamp >= runStart && e.Timestamp <= _h._selectedRunWindowEnd).ToList()
            : allTargetHits.ToList();
        if (targetHits.Count == 0)
        {
            AutoUploadLog.Write($"boss {targetId}: not uploaded - no hit on it was recorded");
            return null;
        }

        // A boss keeps its entity id across wipes and retries, so a whole-history upload would merge
        // every attempt into one fight. The server's hit points tell them apart: each time the boss
        // came back to full health starts a new attempt, and only the last one - the one that ended
        // the fight - is uploaded (a Draupnir run with two wipes before the kill, 2026-10-03).
        if (_h._selectedRunWindowStart is null
            && (_h._source?.Entities as Aion2.Aion2EntityDirectory)?.HitPoints.ResetsOf(targetId) is { Count: > 0 } resets)
        {
            DateTime lastAttempt = resets[^1];
            var lastAttemptHits = targetHits.Where(e => e.Timestamp >= lastAttempt).ToList();
            if (lastAttemptHits.Count > 0)
            {
                targetHits = lastAttemptHits;
            }
        }

        // Only a whole fight is uploaded (the server rejects anything else as "boss_not_killed"): the
        // boss must have been seen dying, and the damage dealt has to cover its hit points - else two
        // failed attempts would pass as one kill. The hit-point frames are the only fight-end signal
        // the protocol decodes so far.
        if (_h._source?.Entities is Aion2EntityDirectory directory && BossNotKilledReason(directory, targetId, targetHits) is { } notKilled)
        {
            AutoUploadLog.Write($"boss {targetId}: not uploaded - {notKilled}");
            return null;
        }

        // Kept separate from the UTC startedAt/endedAt below (those are for the outgoing payload's
        // own fields): heals never target the boss, so they can only be scoped to _h encounter by
        // time window, and that window has to be compared against DamageEvent.Timestamp's own
        // (local) DateTimeKind, not a UTC-converted copy.
        DateTime windowStart = targetHits.Min(e => e.Timestamp);
        DateTime windowEnd = targetHits.Max(e => e.Timestamp);
        return BuildEncounterUpload(targetId, serverFingerprint, serverName, targetHits, windowStart, windowEnd);
    }

    /// <summary>
    /// Fills in the damage the group shields absorbed per player (see <see cref="ShieldSkills"/>), over the same
    /// window and from the same attacker as <c>DamageTaken</c>, so the website can draw the taken-damage bar
    /// part red (got through) and part blue (absorbed). The shield names no caster, so nobody is credited with it.
    /// </summary>
    internal List<ParticipantUpload> AttachAbsorbed(List<ParticipantUpload> participants, int attackerId, DateTime windowStart, DateTime windowEnd)
    {
        var byObject = _h._rows.GroupBy(r => r.ObjectId).ToDictionary(g => g.Key, g => g.First().Name);
        var absorbed = new Dictionary<string, long>();
        foreach (DamageEvent shield in _h._aggregator.Shields)
        {
            if (!ShieldSkills.IsAbsorb(shield) || shield.SourceObjectId != attackerId
                || shield.Timestamp < windowStart || shield.Timestamp > windowEnd
                || !byObject.TryGetValue(shield.TargetObjectId, out string? name))
            {
                continue;
            }

            absorbed[name] = absorbed.GetValueOrDefault(name) + shield.Amount;
        }

        return absorbed.Count == 0
            ? participants
            : participants.Select(p => absorbed.TryGetValue(p.Name, out long amount) ? p with { DamageAbsorbed = amount } : p).ToList();
    }

    /// <summary>Whether the target is a world boss of the field maps (see Aion2HitAverages.IsEstimatedBoss): proven by its NPC id from the game's own traffic.</summary>
    internal bool IsWorldBossTarget(int targetId) => IsWorldBoss(_h._source?.Entities as Aion2EntityDirectory, targetId);

    private static bool IsWorldBoss(Aion2EntityDirectory? directory, int targetId) => directory?.BossNpcIdOf(targetId) is int npc && Aion2.Protocol.Aion2HitAverages.IsEstimatedBoss(npc);

    /// <summary>Who is who in the running game, whatever the player has on show.</summary>
    private Aion2EntityDirectory? Game => (_h._liveSource ?? _h._source)?.Entities as Aion2EntityDirectory;

    /// <summary>How many of the players who hit the target have no name or class yet (their "appeared" or cast frames have not been read). Such rows are left out of the upload.</summary>
    internal int UnresolvedAttackers(int targetId)
    {
        if (Game is not { } directory)
        {
            return 0;
        }

        var unresolved = new HashSet<int>();
        var seen = new HashSet<int>();
        foreach (DamageEvent e in _h._sessions.LastFightWith(targetId)?.Data.Events ?? Array.Empty<DamageEvent>())
        {
            if (e.TargetObjectId != targetId || e.IsHeal || !seen.Add(e.SourceObjectId))
            {
                continue;
            }

            string? name = directory.NameFor(e.SourceObjectId);
            if (name is null || name.StartsWith("Player #", StringComparison.Ordinal) || name.StartsWith("0x", StringComparison.Ordinal) || !ClassCatalog.IsKnownClass(directory.ClassOf(e.SourceObjectId) ?? ""))
            {
                unresolved.Add(e.SourceObjectId);
            }
        }

        return unresolved.Count;
    }

    /// <summary>
    /// A world boss is uploaded only when the data is complete: the players who hit it all have a name and a class (else the upload leaves them out, as happened
    /// with 5 of 1000 players). Waits while that number goes down; gives up when it stands still for 30 s or after 3 minutes.
    /// </summary>
    internal async Task WaitForCompleteWorldBossAsync(int targetId)
    {
        DateTime start = DateTime.UtcNow, lastProgress = start;
        int best = int.MaxValue;
        while (true)
        {
            if (!_bossesToBuild.Contains(targetId))
            {
                return; // built meanwhile: the player left the map or closes the program (UploadKilledBossesNow)
            }

            int open = UnresolvedAttackers(targetId);
            if (open < best)
            {
                best = open;
                lastProgress = DateTime.UtcNow;
            }

            if (open == 0 || DateTime.UtcNow - lastProgress >= TimeSpan.FromSeconds(30) || DateTime.UtcNow - start >= TimeSpan.FromMinutes(3))
            {
                AutoUploadLog.Write($"boss {targetId}: world boss data {(open == 0 ? "complete" : $"as complete as it gets ({open} players without name or class)")} after {(DateTime.UtcNow - start).TotalSeconds:N0} s");
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }

    internal EncounterUploadRequest? BuildEncounterUpload(
        int targetId, string serverFingerprint, string? serverName,
        IReadOnlyList<DamageEvent> targetHits, DateTime windowStart, DateTime windowEnd)
    {
        if (targetHits.Count == 0 || _h._rows.Count == 0)
        {
            AutoUploadLog.Write($"boss {targetId}: not uploaded - none of the players who hit it is known");
            return null;
        }

        double durationSeconds = Math.Max((windowEnd - windowStart).TotalSeconds, 0.001);

        DateTime startedAt = windowStart.ToUniversalTime();
        DateTime endedAt = windowEnd.ToUniversalTime();
        string bossName = _h._targetNames.TryGetValue(targetId, out string? n) ? n : _h.MeterRows.ResolveDisplayName(targetId);

        // Only a boss the game announced and the catalog knows may be uploaded.
        if (!IsKnownBoss(bossName, targetId))
        {
            AutoUploadLog.Write($"boss {targetId} '{bossName}': not uploaded - not in the boss catalog");
            return null;
        }

        // A world boss that was seen dying lost all its hit points: the estimated hits are scaled once to that (see EstimateRescale).
        if (targetHits.Any(e => e.Estimated) && _h._source?.Entities is Aion2EntityDirectory bossDirectory
            && bossDirectory.HitPoints.HighestSeen(targetId) is (> 0 and long bossLost) && bossDirectory.HitPoints.Latest(targetId) is { } bossLatest
            && BossDied(bossDirectory, bossDirectory.HitPoints, targetId, bossLatest)
            && EstimateRescale.FactorFor(targetHits, bossLost) is double rescale)
        {
            targetHits = EstimateRescale.Apply(targetHits, rescale);
            AutoUploadLog.Write($"boss {targetId}: estimated hits scaled by {rescale:N3} to the {bossLost:N0} hit points the boss lost");
        }

        var participants = new List<ParticipantUpload>();
        // Aion 2: the name only exists for players whose "appeared" frame the client saw, and the
        // class for those seen casting - an unnamed "Player #id" or a row without a class the backend
        // knows would make the backend reject the whole upload (class check) or store a nameless
        // player, so only complete rows go in. The own character is told by its name too: the game
        // gives a new object id on a map change, and the old one stops being "local".
        var aion2Directory = _h._source?.Entities as Aion2.Aion2EntityDirectory;
        string? ownName = aion2Directory?.LocalCharacter?.Name;
        // Profile and legion of the OTHER players only go along when the player agreed to it.
        bool shareOthers = MeterSettings.Load().UploadOtherPlayersProfiles;
        // The effects on every player over _h fight, cut once (a crowded world boss has hundreds of rows: no buff table for it, the work would grow with them).
        var buffExtras = aion2Directory is not null && _h._rows.Count <= MaxBuffRows
            ? aion2Directory.Combat.Slice(windowStart, windowEnd, id => aion2Directory.NameFor(id))
            : null;
        // the boss's health over the fight, for the website's group timeline
        IReadOnlyList<int>? bossHp = buffExtras is not null && aion2Directory is not null
            ? TimelineBuilder.BossHp(SessionDataService.HpSeriesOf(aion2Directory, targetId, windowStart, windowEnd, isPlayer: false), windowStart, windowEnd)
            : null;
        // what the players put on the boss, for the website's "effects on the boss"
        IReadOnlyList<BuffUsageUpload>? bossDebuffs = buffExtras is not null && aion2Directory is not null ? BuffUpload.OnBoss(buffExtras, targetId, windowStart, windowEnd, id => aion2Directory.NameFor(id) ?? aion2Directory.MonsterNameFor(id)) : null;

        // One pass over the events instead of one per player: a world boss has a thousand of them, and each rescan of the
        // whole history per row made building the upload take minutes.
        var hitsBySource = targetHits.Where(e => !e.IsHeal).GroupBy(e => e.SourceObjectId).ToDictionary(g => g.Key, g => g.ToList());
        var healsBySource = new Dictionary<int, List<DamageEvent>>();
        var takenByTarget = new Dictionary<int, long>();
        foreach (DamageEvent e in _h._aggregator.Events)
        {
            if (e.Timestamp < windowStart || e.Timestamp > windowEnd)
            {
                continue;
            }

            if (e.IsHeal)
            {
                if (!healsBySource.TryGetValue(e.SourceObjectId, out List<DamageEvent>? heals))
                {
                    healsBySource[e.SourceObjectId] = heals = new List<DamageEvent>();
                }

                heals.Add(e);
            }
            else if (e.SourceObjectId == targetId)
            {
                takenByTarget[e.TargetObjectId] = takenByTarget.GetValueOrDefault(e.TargetObjectId) + e.Amount;
            }
        }

        // The damage curve, adds, time dead and damage taken of every player for the website's analysis of the fight (only where the effects were cut: no crowded world boss).
        Dictionary<int, AnalysisUpload> analysisByPlayer = buffExtras is not null && aion2Directory is not null
            ? FightAnalysis.Build(_h._aggregator.Events, targetId, buffExtras, _h._rows.Select(r => r.ObjectId).ToList(), aion2Directory.IsKnownMonster, windowStart, windowEnd)
            : new Dictionary<int, AnalysisUpload>();

        var emptyEvents = new List<DamageEvent>();
        var targetSpan = targetHits.Where(e => !e.IsHeal).ToList();
        double fightSeconds = targetSpan.Count == 0 ? 0 : (targetSpan.Max(e => e.Timestamp) - targetSpan.Min(e => e.Timestamp)).TotalSeconds;

        // More players than the upload takes (a world boss): the biggest by damage and the own character are worked out in full, nobody else.
        IEnumerable<PlayerRow> uploadRows = _h._rows;
        if (_h._rows.Count > MaxUploadParticipants && !IsWorldBossTarget(targetId))
        {
            uploadRows = _h._rows.Where(r => _h._source?.Entities.IsLocalPlayer(r.ObjectId) == true || (ownName is not null && r.Name == ownName))
                .Concat(_h._rows.Where(r => !(_h._source?.Entities.IsLocalPlayer(r.ObjectId) == true || (ownName is not null && r.Name == ownName)))
                    .OrderByDescending(r => hitsBySource.TryGetValue(r.ObjectId, out List<DamageEvent>? h) ? h.Sum(e => e.Amount) : 0)
                    .Take(MaxUploadParticipants))
                .ToList();
        }

        // who brought the boss's stagger bar down (the game's own drop per hit, matched to the bar's readings)
        StaggerShareResult? stagger = buffExtras is not null
            ? StaggerShare.Compute(targetHits, buffExtras.Staggers, targetId, windowStart, windowEnd, Aion2.Aion2StaggerTable.ValueOf)
            : null;

        foreach (PlayerRow row in uploadRows)
        {
            if (aion2Directory is not null
                && (row.Name.StartsWith("Player #", StringComparison.Ordinal)
                    || row.Name.StartsWith("0x", StringComparison.Ordinal)
                    || !ClassCatalog.IsKnownClass(row.ClassName)))
            {
                continue;
            }

            List<DamageEvent> hitsOnBoss = hitsBySource.GetValueOrDefault(row.ObjectId) ?? emptyEvents;
            // Per the user: heals must be uploaded alongside damage - a pure healer who never hit
            // the boss would otherwise be silently dropped from the roster entirely, so a row
            // survives on EITHER contribution, not damage alone.
            List<DamageEvent> healsBySelf = healsBySource.GetValueOrDefault(row.ObjectId) ?? emptyEvents;
            // Per the user: a group member (row.IsEnemy false - see ApplySide/FactionResolver)
            // must always appear in the roster, even at 0, not just when they happen to land a
            // hit or heal inside _h exact fight's tight damage-derived time window - found from
            // a real healer who buffed/healed the group only before _h window started and
            // landed no heal inside it, so she was silently missing from the whole roster. An
            // actual enemy (or anyone whose side is still unresolved either way) with no
            // contribution to _h target is still skipped - only a known ally survives on
            // presence alone.
            if (hitsOnBoss.Count == 0 && healsBySelf.Count == 0 && row.IsEnemy)
            {
                continue;
            }

            // Aion 2 has no side to tell allies from bystanders, so "an ally survives on presence
            // alone" would put every player standing nearby into the roster - and the backend takes
            // at most 24. A player counts when they hit or healed in _h fight or took hits from the
            // boss; the own character always does.
            if (aion2Directory is not null && hitsOnBoss.Count == 0 && healsBySelf.Count == 0
                && !(ownName is not null && row.Name == ownName)
                && !takenByTarget.ContainsKey(row.ObjectId))
            {
                continue;
            }

            bool isSelf = _h._source?.Entities.IsLocalPlayer(row.ObjectId) == true || (ownName is not null && row.Name == ownName);
            // targetHits, not _aggregator.Events: TargetIDps derives its own duration from
            // whichever events it's given, so passing the full history back in here would silently
            // widen a clustered upload's iDPS window back out to the target id's entire history -
            // targetHits is already scoped to exactly _h fight (see the two BuildEncounterUpload
            // overloads above).
            double idps = fightSeconds > 0 && hitsOnBoss.Count > 0 ? hitsOnBoss.Sum(e => e.Amount) / fightSeconds : 0; // as DpsCalculator.TargetIDps, with the fight's length worked out once
            // Most of the damage is a guess (a crowded world boss, see DamageEvent.Estimated): the row says so, and its crit hits are not known.
            bool estimated = hitsOnBoss.Count > 0 && hitsOnBoss.Count(e => e.Estimated) * 2 > hitsOnBoss.Count;
            var skills = SkillBreakdown.For(hitsOnBoss)
                .Select(s => new SkillUsageUpload(s.Skill, s.Hits, estimated ? 0 : s.CritHits, s.Total, s.Min, s.Max))
                .ToList();
            var healSkills = SkillBreakdown.For(healsBySelf, heals: true)
                .Select(s => new SkillUsageUpload(s.Skill, s.Hits, s.CritHits, s.Total, s.Min, s.Max))
                .ToList();

            long totalHealing = healsBySelf.Sum(e => e.Amount);
            double hps = totalHealing / durationSeconds;
            // NOT row.Damage: that field tracks whatever the Mob/Boss filter currently has
            // selected (see RefreshRows), so it silently went stale/wrong whenever an upload ran
            // while a different filter was active than when the fight itself happened. hitsOnBoss
            // is already independently scoped to exactly _h targetId, the same data idps/skills
            // above are already computed from - a real upload bug (two uploads for the same fight
            // reporting wildly different totalDamage but identical, correct idps) traced back to
            // _h exact line.
            long totalDamage = hitsOnBoss.Sum(e => e.Amount);

            // The opposite direction from hitsOnBoss above: what the BOSS did to _h row, over the
            // same window - answers "who ate the boss's damage" (aggro/tank checks), which
            // totalDamage (dealt TO the boss) cannot. Windowed the same way healsBySelf is, not
            // targetHits-derived, since the boss is the SOURCE here, not the target.
            long damageTaken = takenByTarget.GetValueOrDefault(row.ObjectId);

            // The helpful effects that ran on _h player (uptime, how often, who gave them): the website's buff columns.
            var buffs = buffExtras is not null && aion2Directory is not null
                ? BuffUpload.For(buffExtras, row.ObjectId, windowStart, windowEnd, id => aion2Directory.NameFor(id)).ToList()
                : new List<BuffUsageUpload>();

            participants.Add(new ParticipantUpload(
                row.Name, row.ClassName, row.Faction, isSelf,
                totalDamage, idps, idps, totalHealing, hps, skills, healSkills, damageTaken, buffs,
                shareOthers || isSelf ? aion2Directory?.GuildOf(ProfileIdOf(row), row.Name) : null,
                shareOthers || isSelf ? BuildProfileUpload(ProfileIdOf(row)) : null,
                ServerId: aion2Directory?.ServerIdOf(ProfileIdOf(row)),
                Estimated: estimated,
                CharacterId: CharacterIdFor(aion2Directory, row.Name, aion2Directory?.ServerIdOf(ProfileIdOf(row))),
                Timeline: buffExtras is not null && aion2Directory is not null
                    ? TimelineBuilder.For(buffExtras, row.ObjectId, windowStart, windowEnd, targetId, analysisByPlayer.GetValueOrDefault(row.ObjectId))
                    : null,
                Stagger: stagger?.BySource.GetValueOrDefault(row.ObjectId) ?? 0,
                CombatPower: shareOthers || isSelf ? aion2Directory?.CombatPowerOfName(row.Name, ProfileIdOf(row)) : null));
        }

        // The backend takes at most 300 players of an instance fight: the biggest by damage, the own character always. A world boss has no cut.
        if (participants.Count > MaxUploadParticipants && !IsWorldBossTarget(targetId))
        {
            participants = participants.Where(p => p.IsSelf).Concat(participants.Where(p => !p.IsSelf).OrderByDescending(p => p.TotalDamage))
                .Take(MaxUploadParticipants).ToList();
        }

        // an effect whose giver is nobody of _h fight came from a monster: not a buff (the givers kept are the fight's players)
        var participantNames = participants.Select(p => p.Name).ToHashSet();
        participants = participants.Select(p => p with { Buffs = BuffUpload.KeepGroupSources(p.Buffs ?? Array.Empty<BuffUsageUpload>(), participantNames) }).ToList();

        participants = AttachAbsorbed(participants, targetId, windowStart, windowEnd);

        // Two rows of the own character (the object id changed during the run) would both be "self";
        // the backend wants exactly one, and merges same-named participants itself afterwards.
        if (participants.Count(p => p.IsSelf) > 1)
        {
            ParticipantUpload keep = participants.Where(p => p.IsSelf).MaxBy(p => p.TotalDamage)!;
            participants = participants.Select(p => p.IsSelf && !ReferenceEquals(p, keep) ? p with { IsSelf = false } : p).ToList();
        }

        // The backend requires exactly one isSelf participant per upload (see uploadSchema.ts) -
        // always true for a fight the local player took part in, but a target only a group member
        // hit (e.g. someone else's solo Training Dummy check) still gets tracked here since combat
        // log lines for the whole group are tracked in the same session. Uploading it anyway would
        // just get rejected with a 400 every time - same "nothing to upload" signal as an empty
        // participants list.
        if (participants.Count == 0 || !participants.Any(p => p.IsSelf))
        {
            AutoUploadLog.Write($"boss {targetId} '{bossName}': not uploaded - the own character ({ownName ?? "not known yet"}) is not among its {participants.Count} player(s)");
            return null;
        }

        return new EncounterUploadRequest(
            AppVersion.Text, bossName, startedAt, endedAt, participants, serverFingerprint, serverName,
            Game: "aion2",
            BossNpcId: BossNpcIdOf(targetId),
            BossMaxHp: BossMaxHpOf(targetId),
            BossSpawnMaxHp: (_h._source?.Entities as Aion2EntityDirectory)?.HitPoints.SpawnMaxOf(targetId),
            ServerId: Aion2OwnServerId(),
            GameServer: Aion2GameServerAddress(),
            BossLevel: (_h._source?.Entities as Aion2EntityDirectory)?.NpcLevelOf(targetId),
            BossHp: bossHp,
            BossDebuffs: bossDebuffs,
            BossDebuffsExact: bossDebuffs is null ? null : true,
            StaggerTotal: stagger is { Total: > 0 } ? stagger.Total : null);
    }

    internal static string ServerSlug(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    internal int? Aion2OwnServerId() =>
        (_h._source?.Entities as Aion2EntityDirectory)?.LocalCharacter is { ServerId: > 0 } own ? own.ServerId : null;

    /// <summary>IP:port of the game server the capture is attached to ("193.202.112.97:13328"), the only
    /// thing that tells the regions apart - a server id is reused by every region.</summary>
    internal string? Aion2GameServerAddress() =>
        (_h._source as Aion2.Aion2PacketCombatSource)?.ServerFingerprint is string f && f.StartsWith("aion2:") ? f["aion2:".Length..] : null;

    internal string? Aion2ServerName() =>
        (_h._source?.Entities as Aion2EntityDirectory)?.LocalCharacter is { ServerId: > 0 } own ? Aion2Servers.NameOf(own.ServerId) : null;

    /// <summary>Whether a target is a boss: its NPC id was announced by the game and is in the boss
    /// catalog (<see cref="Aion2BossCatalog"/>).</summary>
    internal bool IsKnownBoss(string name, int targetId) =>
        (_h._source?.Entities as Aion2EntityDirectory)?.BossNpcIdOf(targetId) is not null;

    /// <summary>The NPC id of the boss behind a target, for the upload.</summary>
    internal int? BossNpcIdOf(int targetId) =>
        (_h._source?.Entities as Aion2EntityDirectory)?.BossNpcIdOf(targetId);

    /// <summary>The highest hit-point reading the game sent for a boss, for the upload.</summary>
    internal long? BossMaxHpOf(int targetId) =>
        (_h._source?.Entities as Aion2EntityDirectory)?.HitPoints.HighestSeen(targetId) is > 0 and long hp ? hp : null;

    /// <summary>
    /// The boss targets with hits the hotkey has not sent yet, oldest first. A boss counts as new
    /// again when it took a hit after the last upload (a later attempt on the same entity). The
    /// selected target is always included, sent again on purpose when the user picked it.
    /// </summary>
    internal List<int> PendingBossTargets()
    {
        var knownIds = _h._mobBossEntries.Select(entry => entry.TargetId).ToHashSet();
        var lastHit = new Dictionary<int, (DateTime First, DateTime Last)>();
        foreach (DamageEvent ev in _h._aggregator.Events)
        {
            if (ev.IsHeal || !knownIds.Contains(ev.TargetObjectId))
            {
                continue;
            }

            lastHit[ev.TargetObjectId] = lastHit.TryGetValue(ev.TargetObjectId, out var seen)
                ? (ev.Timestamp < seen.First ? ev.Timestamp : seen.First, ev.Timestamp > seen.Last ? ev.Timestamp : seen.Last)
                : (ev.Timestamp, ev.Timestamp);
        }

        var pending = lastHit
            .Where(kv => !_h._bossUploadedUntil.TryGetValue(kv.Key, out DateTime sent) || kv.Value.Last > sent)
            .Where(kv => BossFightFinished(kv.Key))
            .OrderBy(kv => kv.Value.First)
            .Select(kv => kv.Key)
            .ToList();
        if (_h._selectedTargetId is int selected && knownIds.Contains(selected) && !pending.Contains(selected) && BossFightFinished(selected))
        {
            pending.Add(selected);
        }

        return pending;
    }

    /// <summary>
    /// The upload hotkey / button: sends EVERY boss fight not sent yet, not just one. It used to send a
    /// single boss - the one picked in the Mob/Boss filter or else the one hit last - so a fight
    /// the filter was not pointing at (Thamon, the second boss of a Vakron Sky Island run, went missing
    /// from three runs on 2026-10-04) simply never went online. The server merges what the group's
    /// members send, so sending a fight twice is harmless; it is just not done without a new hit.
    /// </summary>
    internal async void OnUploadCurrentBossClicked(object sender, RoutedEventArgs e) => await CrashLog.GuardAsync("OnUploadCurrentBossClicked", () => OnUploadCurrentBossClickedCore(sender, e));

    private async Task OnUploadCurrentBossClickedCore(object sender, RoutedEventArgs e)
    {
        if (!PrivacyConsent.EnsureForUploadSwitch(_h.OwnerWindow))
        {
            return;
        }

        List<int> targetIds = PendingBossTargets();
        if (targetIds.Count == 0)
        {
            // No boss fight, but Aion 2 still has characters worth uploading (per the user).
            if (_h._source?.Entities is Aion2.Aion2EntityDirectory)
            {
                await UploadPlayersOnlyAsync();
                return;
            }

            ShowUploadStatus(_h._mobBossEntries.Count == 0 ? "No boss fights recorded yet."
                : _h._mobBossEntries.Any(entry => !BossFightFinished(entry.TargetId)) ? "Nothing to upload - the boss is still alive (a failed attempt is not uploaded)."
                : "Every boss fight is already uploaded.");
            return;
        }

        if (_h.ResolveServerIdentity() is not (string fingerprint, var displayName))
        {
            ShowUploadStatus(ServerNotIdentified);
            return;
        }

        ShowUploadStatus(targetIds.Count == 1 ? "Uploading..." : $"Uploading {targetIds.Count} boss fights...");

        var uploadedNames = new List<string>();
        string? lastError = null;
        bool nothingRecorded = false;
        bool first = true;
        foreach (int targetId in targetIds)
        {
            if (!first)
            {
                await Task.Delay(100);
            }

            first = false;
            var payload = BuildWholeFight(targetId, fingerprint, displayName);
            if (payload is null)
            {
                nothingRecorded = true;
                continue;
            }

            UploadResult result = await SendEncounter(payload);

            _h.NoteEncounterLink(payload, result);
            if (result.Success)
            {
                uploadedNames.Add(payload.BossNpcName);
                _h._bossUploadedUntil[targetId] = _h._aggregator.Events
                    .Where(ev => !ev.IsHeal && ev.TargetObjectId == targetId)
                    .Max(ev => ev.Timestamp);
            }
            else
            {
                lastError = result.Error;
            }
        }

        if (uploadedNames.Count > 0)
        {
            ShowUploadStatus(uploadedNames.Count == 1
                ? "Uploaded."
                : $"Uploaded {uploadedNames.Count} boss fights: {string.Join(", ", uploadedNames)}.");
        }
        else
        {
            ShowUploadStatus(lastError is not null ? $"Upload failed: {lastError}" : nothingRecorded ? "Nothing recorded for _h boss yet." : "Nothing to upload.");
        }
    }

    /// <summary>Aion 2 without a boss fight: uploads the own character and every other player whose
    /// name, class and equipment were read from the network, as profiles only (no encounter).</summary>
    internal async Task UploadPlayersOnlyAsync()
    {
        if (_h.ResolveServerIdentity() is not (string fingerprint, var displayName))
        {
            ShowUploadStatus(ServerNotIdentified);
            return;
        }

        var payload = BuildProfilesUpload(fingerprint, displayName);
        if (payload is null)
        {
            ShowUploadStatus("No character data to upload yet - log in once with the meter running.");
            return;
        }

        ShowUploadStatus($"Uploading {payload.Participants.Count} character(s)...");
        UploadResult result = await UploadClient.SendProfilesAsync(payload);
        ShowUploadStatus(result.Success ? $"Uploaded {payload.Participants.Count} character(s)." : $"Upload failed: {result.Error}");
    }

    internal void ScheduleOwnProfileUpload(int delaySeconds = 8)
    {
        // Always runs (but never in a headless mode): besides the upload it keeps the "legion member" flag of the settings up to date.
        if (AppCore.Headless)
        {
            return;
        }

        StartLoginDumpTimer();
        StartNetworkLogTimer();
        if (_profileUploadTimer is null)
        {
            _profileUploadTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            _profileUploadTimer.Tick += async (_, _) =>
            {
                _profileUploadTimer.Stop();
                UpdateLoginShareEligibility();
                if (MeterSettings.Load().AutoUploadProfile)
                {
                    await UploadOwnProfileAsync();
                    await UploadInspectedAsync();
                }

            };
        }

        _profileUploadTimer.Stop();
        _profileUploadTimer.Interval = TimeSpan.FromSeconds(delaySeconds);
        _profileUploadTimer.Start();
    }

    /// <summary>Whether the player has a character in the legion (see <see cref="LegionShare"/>), with what the running game says about the one that is played.</summary>
    internal bool IsLoginShareEligible() =>
        _h._source?.Entities is Aion2.Aion2EntityDirectory { LocalCharacter: { } own } directory
        && LegionShare.HasMember(Aion2.Aion2Tickets.Snapshot(), (own.Name, own.ServerId,
            directory.GuildOf(own.CombatId, own.Name) is { Length: > 0 } guild ? guild : directory.AccountLegionOf(own.Name)));

    /// <summary>Remembers in the settings whether the player is in that legion (decides whether the settings show the switches); a change starts or stops what hangs on it.</summary>
    internal void UpdateLoginShareEligibility()
    {
        if (_h._source?.Entities is not Aion2.Aion2EntityDirectory { LocalCharacter: not null })
        {
            return;
        }

        bool eligible = IsLoginShareEligible();
        var settings = MeterSettings.Load();
        if (settings.LoginShareEligible != eligible)
        {
            settings.LoginShareEligible = eligible;
            settings.Save();
            Aion2.Capture.DebugRecording.Enabled = !AppCore.Headless && settings.RecordsNetworkTraffic;
            Aion2.Capture.LoginCapture.Enabled = settings.SharesLogin;
            _h.Overlays.ApplyHotkeys(settings);
        }
    }

    /// <summary>Its own timer: the profile upload waits for a quiet moment, which an active player never gives it (stat frames keep coming).</summary>
    internal void StartLoginDumpTimer()
    {
        if (_loginDumpTimer is not null)
        {
            return;
        }

        _loginDumpTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _loginDumpTimer.Tick += async (_, _) => await UploadLoginDumpAsync();
        _loginDumpTimer.Start();
    }

    internal async Task UploadLoginDumpAsync()
    {
        if (_loginDumpBusy || !Aion2.Capture.LoginCapture.Pending)
        {
            return;
        }

        _loginDumpBusy = true;
        try
        {
            if (!MeterSettings.Load().SharesLogin)
            {
                return;
            }

            Aion2.Capture.LoginCapture.Flush();
            while (Aion2.Capture.LoginCapture.Next() is { } item)
            {
                // Only for a character the login's character list put in that legion, on that server; anything else is dropped unsent.
                if (_h._source?.Entities is not Aion2.Aion2EntityDirectory { LocalCharacter: { } own } directory
                    || own.ServerId != LoginShareServerId
                    || !string.Equals(directory.AccountLegionOf(item.Name)?.Trim(), LoginShareLegion, StringComparison.OrdinalIgnoreCase))
                {
                    Aion2.Capture.LoginCapture.Done(item.Name);
                    continue;
                }

                var request = new LoginDumpUploadRequest(AppVersion.Text, item.Name, LoginShareLegion, own.ServerId, Aion2GameServerAddress(), Convert.ToBase64String(item.Gzip));
                UploadResult result = await UploadClient.SendLoginDumpAsync(request);
                AutoUploadLog.Write(result.Success ? $"login of {item.Name}: {item.Gzip.Length / 1024} KB sent to the legion analysis" : $"login of {item.Name}: not sent - {result.Error}");
                if (!result.Success)
                {
                    break; // tried again with the next tick
                }

                Aion2.Capture.LoginCapture.Done(item.Name);
            }
        }
        finally
        {
            _loginDumpBusy = false;
        }
    }

    /// <summary>True while the legion's network log may be sent: the switch is on, uploads are agreed to, and the character is (or was last seen) in that legion on that server.</summary>
    internal bool NetworkLogMaySend(MeterSettings settings) =>
        !AppCore.Headless && settings.SharesNetworkLog;

    /// <summary>The hotkey of the network log: notes the time of the press (it goes with the upload, so the file can be searched around it) and sends what is new. A short line over the game says what came of it.</summary>
    internal async Task UploadNetworkLogAsync()
    {
        MeterSettings settings = MeterSettings.Load();
        if (!NetworkLogMaySend(settings))
        {
            NoteNetworkLogBlocked(settings);
            HotkeyNotice.Say(LocalizationManager.Instance[settings.ShareNetworkLog ? "NetworkLog.Notice.Privacy" : "NetworkLog.Notice.Off"], good: false);
            return;
        }

        Upload.NetworkLogUpload.Mark();
        HotkeyNotice.Say(LocalizationManager.Instance["NetworkLog.Notice.Sending"], good: true);
        (int sent, string? error) = await SendNetworkLogAsync("hotkey");
        _networkLogAsked = _networkLogOwed;
        HotkeyNotice.Say(NetworkLogNotice(sent, error), good: error is null);
    }

    /// <summary>An upload of the network log did not get through: it is tried again as soon as the server answers.</summary>
    private bool _networkLogOwed;

    /// <summary>The player pressed the key for it, so the later upload is told as well.</summary>
    private bool _networkLogAsked;

    /// <summary>What the player reads after the hotkey.</summary>
    internal static string NetworkLogNotice(int sent, string? error)
    {
        var loc = LocalizationManager.Instance;
        return error == Upload.NetworkLogUpload.StillRunning ? loc["NetworkLog.Notice.Running"]
            : IsTransientUploadError(error) ? loc["NetworkLog.Notice.Later"]
            : error is not null ? string.Format(loc["NetworkLog.Notice.Failed"], error.Length > 120 ? error[..120] + "…" : error)
            : loc[sent > 0 ? "NetworkLog.Notice.Sent" : "NetworkLog.Notice.Nothing"];
    }

    /// <summary>The switch is on and still nothing may go: the upload log says why.</summary>
    private static void NoteNetworkLogBlocked(MeterSettings settings)
    {
        if (settings.ShareNetworkLog)
        {
            AutoUploadLog.Write(PrivacyConsent.IsAccepted(settings) ? "network log: not sent - no own character is known to be in the legion" : "network log: not sent - the privacy policy is not accepted");
        }
    }

    private async Task<(int Sent, string? Error)> SendNetworkLogAsync(string why)
    {
        (int sent, string? error) = await Upload.NetworkLogUpload.SendAsync(LoginShareLegion, LoginShareServerId, Aion2GameServerAddress(), TimeSpan.Zero, CancellationToken.None);
        AutoUploadLog.Write(error is null ? $"network log ({why}): {sent} slice(s) sent" : $"network log ({why}): {sent} slice(s) sent, then stopped - {error}");
        if (error != Upload.NetworkLogUpload.StillRunning)
        {
            _networkLogOwed = IsTransientUploadError(error);
        }

        return (sent, error);
    }

    /// <summary>Every hour while the switch is on, the new part of the recording goes up, so what is left at the end is small; a minute after the start, what an earlier run left.</summary>
    internal void StartNetworkLogTimer()
    {
        if (_networkLogTimer is not null)
        {
            return;
        }

        int minutes = 0;
        _networkLogTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _networkLogTimer.Tick += async (_, _) =>
        {
            minutes++;
            MeterSettings settings = MeterSettings.Load();
            if (!NetworkLogMaySend(settings))
            {
                if (minutes % 60 == 0)
                {
                    NoteNetworkLogBlocked(settings);
                }

                return;
            }

            string folder = Aion2.Capture.DebugRecording.FolderPath;
            IReadOnlyList<string> own = Aion2.Capture.DebugRecording.FilesOfThisRun();
            Upload.NetworkLogUpload.Remember(folder, own);
            if (minutes % 60 == 0)
            {
                await SendNetworkLogAsync("hourly");
            }
            else if (_networkLogOwed && minutes % 5 == 0 && !ServerReach.Failing)
            {
                (int sent, string? error) = await SendNetworkLogAsync("the server answers again");
                if (error is null && _networkLogAsked)
                {
                    _networkLogAsked = false;
                    HotkeyNotice.Say(NetworkLogNotice(sent, null), good: true);
                }
            }
            else if (minutes == 1 && (Upload.NetworkLogUpload.HasLeftovers(folder, own) || Upload.NetworkLogUpload.HasNewErrors(CrashLog.Path, folder)))
            {
                await SendNetworkLogAsync("rest of an earlier run"); // the program was ended by an update, or it crashed
            }
        };
        _networkLogTimer.Start();
    }

    internal System.Windows.Threading.DispatcherTimer? _networkLogTimer;

    /// <summary>Windows asks whether it may shut down (see ShutdownGuard): what is new is sent on another thread, and the task tells when it is through. Null when nothing is to be sent.</summary>
    internal Task? BeginNetworkLogOnShutdown()
    {
        if (!NetworkLogMaySend(MeterSettings.Load()))
        {
            return null;
        }

        string? game = Aion2GameServerAddress();
        return Task.Run(async () =>
        {
            (int sent, string? error) = await Upload.NetworkLogUpload.SendAsync(LoginShareLegion, LoginShareServerId, game, TimeSpan.FromMinutes(2), CancellationToken.None);
            AutoUploadLog.Write(error is null ? $"network log (shutdown): {sent} slice(s) sent" : $"network log (shutdown): {sent} slice(s) sent, then stopped - {error}");
        });
    }

    /// <summary>The program ends: the upload of what is new starts at once in the background, while the windows are already gone (see <see cref="FinishNetworkLogOnExit"/>). Null when nothing is to be sent.</summary>
    internal Task<(int Sent, string? Error)>? StartNetworkLogOnExit()
    {
        if (!NetworkLogMaySend(MeterSettings.Load()))
        {
            return null;
        }

        string? game = Aion2GameServerAddress();
        return Task.Run(() => Upload.NetworkLogUpload.SendAsync(LoginShareLegion, LoginShareServerId, game, TimeSpan.FromMinutes(2), CancellationToken.None));
    }

    /// <summary>
    /// The last thing the program does, with every window and the tray symbol already gone: waits for the upload that <see cref="StartNetworkLogOnExit"/> started (at most
    /// <paramref name="limit"/>) and sends the few seconds that came after it. The player sees the program end at once; the process lives on until this is through.
    /// </summary>
    internal void FinishNetworkLogOnExit(Task<(int Sent, string? Error)>? started, TimeSpan limit)
    {
        if (started is null)
        {
            return;
        }

        try
        {
            string? game = Aion2GameServerAddress();
            var tail = started.ContinueWith(_ => Upload.NetworkLogUpload.SendAsync(LoginShareLegion, LoginShareServerId, game, TimeSpan.Zero, CancellationToken.None).GetAwaiter().GetResult(), TaskScheduler.Default);
            if (tail.Wait(limit))
            {
                (int sent, string? error) = tail.Result;
                AutoUploadLog.Write(error is null ? $"network log at exit: through, last slice(s): {sent}" : $"network log at exit: stopped - {error}");
            }
            else
            {
                AutoUploadLog.Write("network log at exit: not through within the time allowed");
            }
        }
        catch (Exception ex)
        {
            AutoUploadLog.Write($"network log at exit: {ex.Message}");
        }
    }

    /// <summary>The automatic upload follows the capture, not the list on show: a boss may die, or the player leave its map, while he looks at an earlier stay.</summary>
    internal void WatchBosses(CombatBatch live)
    {
        NoteBossActivity(live.Damage);
        NoteDefeatedBosses();
        if (live.ZoneChanges.Count > 0)
        {
            UploadKilledBossesNow();
        }
    }

    /// <summary>
    /// The upload of a defeated boss follows its hit points, not the kill notices of the stream (those go to the log): the hit points reach 0 when it dies (checked on a
    /// Fire Temple run, 2026-10-05: every boss's last reading is 0). A boss at 0 is queued for the
    /// automatic upload; one that wiped the group (back at full health) never is.
    /// </summary>
    internal void NoteDefeatedBosses()
    {
        if ((AppCore.Headless && !WatchInHeadless) || Game is not { } directory)
        {
            return;
        }

        var defeated = new List<int>();
        DateTime now = TargetPickerService.ClockNow();
        foreach ((int entityId, _) in directory.KnownBosses())
        {
            if (!_h.TargetPicker._bossActivity.TryGetValue(entityId, out (DateTime First, DateTime Last) activity))
            {
                continue; // nobody has hit it: some are announced with no health before their fight begins
            }

            bool quietLong = now - activity.Last >= BossQuietBeforeUpload && activity.Last - activity.First >= BossMinFightLength;
            if (directory.HitPoints.Latest(entityId) is not { } hp)
            {
                // No hit-point reading ever came for _h boss (some never send one): all that says
                // it is over is that nobody has hit it for a while after a real fight. Without _h
                // such a boss was never uploaded by itself and had to be sent by hand.
                if (quietLong)
                {
                    AutoUploadLog.Write($"boss {entityId}: no HP reading, quiet for {BossQuietBeforeUpload.TotalSeconds:0} s after a fight");
                    defeated.Add(entityId);
                    _h.TargetPicker._bossActivity.Remove(entityId);
                }

                continue;
            }

            if (hp.Hp > 0)
            {
                _defeatNoted.Remove(entityId);
                // The last reading before the kill can stop just short of 0 (the final frame is
                // lost or never sent): within 0.5 % and quiet for a few seconds counts as dead.
                if (hp.Hp <= (directory.HitPoints.HighestSeen(entityId) ?? 0) * 0.005
                    && now - activity.Last >= TimeSpan.FromSeconds(5) && _defeatNoted.Add(entityId))
                {
                    defeated.Add(entityId);
                }
            }
            else if (_defeatNoted.Add(entityId))
            {
                defeated.Add(entityId);
            }
        }

        NoteBossesToUpload(defeated);
    }

    internal void NoteBossActivity(IReadOnlyList<DamageEvent> events)
    {
        if (events.Count == 0 || Game is not { } directory)
        {
            return;
        }

        foreach (DamageEvent e in events)
        {
            if (e.IsHeal || directory.BossNpcIdOf(e.TargetObjectId) is null)
            {
                continue;
            }

            _h.TargetPicker._bossActivity[e.TargetObjectId] = _h.TargetPicker._bossActivity.TryGetValue(e.TargetObjectId, out var a)
                // A pause _h long means a new stretch (second kill of the same boss entity).
                && e.Timestamp - a.Last < BossQuietBeforeUpload + BossQuietBeforeUpload
                ? (a.First, e.Timestamp > a.Last ? e.Timestamp : a.Last)
                : (e.Timestamp, e.Timestamp);
        }
    }

    /// <summary>
    /// Whether a boss fight can be uploaded: the boss is dead (hit points 0, or within 0.5 % of it when
    /// the last frame was lost), or no hit-point reading exists to say otherwise. A boss that is still
    /// alive is a failed attempt - the group wiped or left - and goes nowhere.
    /// </summary>
    internal bool BossFightFinished(int targetId)
    {
        if ((_h._source?.Entities as Aion2EntityDirectory)?.HitPoints is not { } hitPoints || hitPoints.Latest(targetId) is not { } latest)
        {
            return true;
        }

        return BossDied(_h._source!.Entities as Aion2EntityDirectory, hitPoints, targetId, latest);
    }

    /// <summary>The boss died: its last hit-point reading is 0 (or within 0.5 % of it), or the server removed it
    /// as dead (reason 3) - which covers a lost final reading. A boss that read 100 % again or vanished alive
    /// (reason 7, the instance was closed) did not die.</summary>
    internal static bool BossDied(Aion2EntityDirectory? directory, Aion2HitPoints hitPoints, int targetId, HpSample latest)
    {
        if (latest.Hp <= (hitPoints.HighestSeen(targetId) ?? 0) * 0.005)
        {
            return true;
        }

        return directory?.RemovalOf(targetId) is { Reason: Aion2EntityDirectory.RemovedDead };
    }

    /// <summary>
    /// Why the fight does not count as a kill, or null when it does: the boss must have been seen dying
    /// (see <see cref="BossDied"/>) and the hits on it must add up to at least <see cref="MinKillDamageShare"/>
    /// of its highest reading. No reading at all counts as "not proven" - an empty run slipped through
    /// that way (Run 421).
    /// </summary>
    internal static string? BossNotKilledReason(Aion2EntityDirectory directory, int targetId, List<DamageEvent> targetHits)
    {
        Aion2HitPoints hitPoints = directory.HitPoints;
        if (hitPoints.HighestSeen(targetId) is not (> 0 and long maxHp) || hitPoints.Latest(targetId) is not { } latest)
        {
            return "no hit-point reading of the boss";
        }

        if (!BossDied(directory, hitPoints, targetId, latest))
        {
            return $"the boss was not seen dying (last reading {latest.Hp} of {maxHp})";
        }

        if (targetHits.Any(e => e.Estimated))
        {
            // A crowded world boss: the damage of the others is estimated and cannot prove the kill by its sum (the server sends only the hits' notices).
            // The boss was seen dying above. The estimate never adds up to the whole, so the line is lower: 75 % of the hit points (constants.ts MIN_WORLD_BOSS_DAMAGE_SHARE).
            double estimatedDamage = targetHits.Sum(e => (double)e.Amount);
            return estimatedDamage >= maxHp * 0.75 ? null : $"world boss: damage {estimatedDamage:N0} covers less than 75 % of the boss's {maxHp:N0} hit points";
        }

        double damage = targetHits.Sum(e => (double)e.Amount);
        return damage >= maxHp * MinKillDamageShare ? null : $"damage {damage:N0} covers less than {MinKillDamageShare:P0} of the boss's {maxHp:N0} hit points";
    }

    internal void NoteBossesToUpload(IEnumerable<int> bossEntityIds)
    {
        if (!SendsBosses)
        {
            return;
        }

        bool added = false;
        foreach (int entityId in bossEntityIds)
        {
            if (_bossesToUpload.Add(entityId))
            {
                added = true;
                AutoUploadLog.Write($"boss {entityId} queued for the automatic upload");
            }
        }

        if (_bossesToUpload.Count == 0)
        {
            return;
        }

        if (_bossUploadTimer is null)
        {
            _bossUploadTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _bossUploadTimer.Tick += async (_, _) =>
            {
                _bossUploadTimer.Stop();
                await UploadKilledBossesAsync();
            };
        }

        // Restart the 4 s wait only when something new was queued. This runs on every poll tick;
        // restarting it on each of them (while a boss was waiting) pushed the upload back forever,
        // so the automatic upload fired only now and then.
        if (added || !_bossUploadTimer.IsEnabled)
        {
            _bossUploadTimer.Stop();
            _bossUploadTimer.Start();
        }
    }

    /// <summary>aiondps.com cannot be reached for a longer time, or can again: a line over the game, once each; while it lasts the footer of the main window says so too.</summary>
    internal void OnServerReach(DateTime? lostSinceUtc)
    {
        AutoUploadLog.Write(lostSinceUtc is { } lost ? $"aiondps.com not reached since {lost:HH:mm} UTC" : "aiondps.com reached again");
        if (lostSinceUtc is null)
        {
            ScheduleOwnProfileUpload(); // the fights and the network log come by themselves
        }

        HotkeyNotice.Say(lostSinceUtc is { } since ? ServerLostText(since) : LocalizationManager.Instance["Upload.ServerBack"], good: lostSinceUtc is null);
    }

    internal static string ServerLostText(DateTime sinceUtc) => string.Format(LocalizationManager.Instance["Upload.ServerLost"], sinceUtc.ToLocalTime().ToString("t"));

    /// <summary>Upload errors read "503 Service Unavailable: ..." for an answer of the server and the exception's text for a connection that did not work.</summary>
    internal static bool IsTransientUploadError(string? error)
    {
        if (string.IsNullOrEmpty(error) || UploadClient.IsBlocked || error.StartsWith("The privacy policy", StringComparison.Ordinal) || error.StartsWith("Old client", StringComparison.Ordinal))
        {
            return false;
        }

        if (error.Length >= 3 && char.IsDigit(error[0]) && char.IsDigit(error[1]) && char.IsDigit(error[2]))
        {
            int status = int.Parse(error[..3]);
            return status >= 500 || status is 408 or 429;
        }

        return true;
    }

    /// <summary>The upload of a boss's whole fight, worked out beside the list on show. It used to be built from that list, turned to the dead boss and back once the server had answered: with
    /// a server that could not be reached the list stood on the dead boss while the next one was fought (2026-12-27).</summary>
    private EncounterUploadRequest? BuildWholeFight(int targetId, string fingerprint, string? displayName) =>
        _h.WithRowsOf(targetId, () => BuildEncounterUpload(targetId, fingerprint, displayName));

    /// <summary>Sends a boss fight; a test puts a server that does not answer in its place.</summary>
    internal static Func<EncounterUploadRequest, Task<UploadResult>> SendEncounter = UploadClient.SendAsync;

    /// <summary>The wait after a boss's death is over: its fight is built, kept on the disk and sent.</summary>
    internal async Task UploadKilledBossesAsync()
    {
        List<int> targetIds = TakeKilledBosses();
        foreach (int targetId in targetIds)
        {
            if (IsWorldBoss(Game, targetId))
            {
                await WaitForCompleteWorldBossAsync(targetId);
            }

            await UploadBossAsync(targetId);
        }
    }

    /// <summary>The same at once, for every boss still waiting: the player leaves the map, the capture starts anew or the program ends. No further hit can come in, and the game hands the
    /// players' ids out again on the next map. What cannot be sent any more lies on the disk for the next start.</summary>
    internal void UploadKilledBossesNow()
    {
        TakeKilledBosses();
        foreach (int targetId in _bossesToBuild.ToList())
        {
            _ = UploadBossAsync(targetId);
        }
    }

    private List<int> TakeKilledBosses()
    {
        List<int> targetIds = _bossesToUpload.ToList();
        _bossesToUpload.Clear();
        _bossesToBuild.UnionWith(targetIds);
        if (targetIds.Count > 0)
        {
            AutoUploadLog.Write($"automatic upload starts for {targetIds.Count} boss(es)");
        }

        return targetIds;
    }

    private Task UploadBossAsync(int targetId) => CrashLog.GuardAsync("the boss upload", async () =>
    {
        if (!_bossesToBuild.Remove(targetId))
        {
            return; // built already, see UploadKilledBossesNow
        }

        EncounterUploadRequest? payload = _h.WithRowsOf(targetId, () =>
        {
            if (_h.ResolveServerIdentity() is (string fingerprint, var displayName))
            {
                return BuildEncounterUpload(targetId, fingerprint, displayName);
            }

            AutoUploadLog.Write($"boss {targetId}: not uploaded - server not identified");
            ShowUploadStatus(ServerNotIdentified);
            return null;
        });
        if (payload is null)
        {
            return; // the reason is in the log
        }

        // The very same fight (byte for byte) is never sent a second time: it adds nothing, and the server would turn it away anyway.
        string payloadHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload))));
        if (!_sentBossPayloads.Add(payloadHash))
        {
            AutoUploadLog.Write($"boss {targetId} '{payload.BossNpcName}': identical to the one sent before, not sent again");
            return;
        }

        if (_outbox.Keep(payload))
        {
            await SendWaitingFightsAsync();
        }
        else
        {
            NoteFightSent(payload, await SendEncounter(payload)); // the disk refuses: one try without it
        }
    });

    /// <summary>Sends the boss fights that wait on the disk: the one just finished and what could not be sent before. On a thread of its own, from the files alone: the windows have no part in it.</summary>
    internal Task SendWaitingFightsAsync() => AppCore.Headless
        ? _outbox.SendAsync(SendEncounter, IsTransientUploadError, NoteFightSent)
        : Task.Run(() => _outbox.SendAsync(SendEncounter, IsTransientUploadError, (fight, result) => _h.Dispatcher.BeginInvoke(() => NoteFightSent(fight, result))));

    private void NoteFightSent(EncounterUploadRequest fight, UploadResult result)
    {
        _h.NoteEncounterLink(fight, result);
        AutoUploadLog.Write($"boss '{fight.BossNpcName}' of {fight.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm}: "
            + (result.Success ? "uploaded" : IsTransientUploadError(result.Error) ? "waits, " + result.Error : "refused: " + result.Error));
    }

    /// <summary>Every 90 seconds what still waits is tried again, also what an earlier run of the program left.</summary>
    internal void StartOutboxTimer()
    {
        if (AppCore.Headless || _outboxTimer is not null)
        {
            return;
        }

        _outboxTimer = new System.Windows.Threading.DispatcherTimer { Interval = OutboxEvery };
        _outboxTimer.Tick += async (_, _) => await CrashLog.GuardAsync("the waiting fights", async () =>
        {
            if (!_outbox.IsEmpty && PrivacyConsent.CanUpload && MeterSettings.Load().AutoUploadBoss)
            {
                await SendWaitingFightsAsync();
            }
        });
        _outboxTimer.Start();
    }

    internal async Task UploadOwnProfileAsync()
    {
        if (_h._source?.Entities is not Aion2.Aion2EntityDirectory { LocalCharacter: { Restored: false } own } directory
            || directory.LocalEquipment.Count == 0)
        {
            return;
        }

        if (_h.ResolveServerIdentity() is not (string fingerprint, var displayName))
        {
            if (!_profileUploadHintShown)
            {
                _profileUploadHintShown = true;
                ShowUploadStatus(ServerNotIdentified);
            }

            return;
        }

        ProfilesUploadRequest? payload = BuildProfilesUpload(fingerprint, displayName, ownOnly: true);
        if (payload is null)
        {
            return;
        }

        string hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(
            System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload.Participants))));
        if (hash == _lastProfileUploadHash)
        {
            return;
        }

        UploadResult result = await UploadClient.SendProfilesAsync(payload);
        if (result.Success)
        {
            _lastProfileUploadHash = hash;
            ShowUploadStatus($"Profile of {own.Name} uploaded ({displayName}).");
        }
        else
        {
            ShowUploadStatus($"Profile upload failed: {result.Error}");
        }
    }

    internal void NoteArenaLeft(CombatBatch batch)
    {
        foreach (ZoneChange zone in batch.ZoneChanges)
        {
            if (Aion2.Protocol.Aion2Zones.IsArena(_h._lastZoneSeen) && !Aion2.Protocol.Aion2Zones.IsArena(zone.ZoneId))
            {
                ScheduleArenaUpload();
            }

            _h._lastZoneSeen = zone.ZoneId;
        }
    }

    internal void ScheduleArenaUpload()
    {
        if (AppCore.Headless)
        {
            return;
        }

        var settings = MeterSettings.Load();
        if (!settings.AutoUploadProfile || !settings.UploadOtherPlayersProfiles)
        {
            return;
        }

        if (_arenaUploadTimer is null)
        {
            _arenaUploadTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _arenaUploadTimer.Tick += async (_, _) =>
            {
                _arenaUploadTimer.Stop();
                await UploadArenaPlayersAsync();
            };
        }

        _arenaUploadTimer.Stop();
        _arenaUploadTimer.Start();
    }

    internal async Task UploadArenaPlayersAsync()
    {
        var settings = MeterSettings.Load();
        if (_arenaUploadBusy || !settings.AutoUploadProfile || !settings.UploadOtherPlayersProfiles
            || _h._source?.Entities is not Aion2.Aion2EntityDirectory { LocalCharacter: { Restored: false } } directory
            || directory.LocalEquipment.Count == 0
            || _h.ResolveServerIdentity() is not (string fingerprint, var displayName))
        {
            return;
        }

        IReadOnlySet<string> pending = directory.ArenaNamesToUpload();
        if (pending.Count == 0 || BuildProfilesUpload(fingerprint, displayName, onlyNames: pending) is not { } request)
        {
            return;
        }

        // The server turns away a player without faction or server; those stay pending (the next arena or the next character record tries again).
        var ready = request.Participants.Where(p => p.IsSelf || (p.Faction.Length > 0 && p.ServerId is > 0)).ToList();
        var names = ready.Where(p => !p.IsSelf).Select(p => p.Name).ToList();
        if (names.Count == 0)
        {
            return;
        }

        _arenaUploadBusy = true;
        try
        {
            UploadResult result = await UploadClient.SendProfilesAsync(request with { Participants = ready });
            if (result.Success)
            {
                directory.MarkArenaUploaded(names);
                AutoUploadLog.Write($"profile upload of the arena players: {names.Count} ({string.Join(", ", names.Take(25))})");
            }
            else
            {
                AutoUploadLog.Write($"profile upload of the arena players failed: {result.Error}");
            }
        }
        finally
        {
            _arenaUploadBusy = false;
        }
    }

    internal void ScheduleInspectedUpload()
    {
        if (AppCore.Headless)
        {
            return;
        }

        var settings = MeterSettings.Load();
        if (!settings.AutoUploadProfile || !settings.UploadOtherPlayersProfiles)
        {
            return;
        }

        if (_inspectedUploadTimer is null)
        {
            _inspectedUploadTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _inspectedUploadTimer.Tick += async (_, _) =>
            {
                _inspectedUploadTimer.Stop();
                await UploadInspectedAsync();
            };
        }

        _inspectedUploadTimer.Stop();
        _inspectedUploadTimer.Start();
    }

    internal async Task UploadInspectedAsync()
    {
        var settings = MeterSettings.Load();
        if (_inspectedUploadBusy || !settings.AutoUploadProfile || !settings.UploadOtherPlayersProfiles
            || _h._source?.Entities is not Aion2.Aion2EntityDirectory { LocalCharacter: { Restored: false } } directory
            || directory.LocalEquipment.Count == 0
            || _h.ResolveServerIdentity() is not (string fingerprint, var displayName))
        {
            return;
        }

        // The windows not yet sent (a newer window of the same name counts as new); older ones than a day are left alone, so the first start
        // after an update does not send what was looked at weeks ago.
        var pending = directory.InspectedPlayers()
            .Where(p => p.UploadedAt is null && p.ReceivedAt > DateTime.Now.AddHours(-24))
            .ToDictionary(p => p.Name, p => p.ReceivedAt, StringComparer.Ordinal);
        if (pending.Count == 0)
        {
            return;
        }

        ProfilesUploadRequest? request = BuildProfilesUpload(fingerprint, displayName, onlyNames: pending.Keys.ToHashSet(StringComparer.Ordinal));
        if (request is null)
        {
            return;
        }

        // The server turns away a player without faction or server; those stay pending.
        var ready = request.Participants.Where(p => p.IsSelf || (p.Faction.Length > 0 && p.ServerId is > 0)).ToList();
        var names = ready.Where(p => !p.IsSelf).Select(p => p.Name).ToList();
        if (names.Count == 0)
        {
            return;
        }

        _inspectedUploadBusy = true;
        try
        {
            UploadResult result = await UploadClient.SendProfilesAsync(request with { Participants = ready });
            if (result.Success)
            {
                foreach (string name in names)
                {
                    directory.MarkInspectedUploaded(name, pending[name]);
                }

                ShowUploadStatus($"Profile of {string.Join(", ", names)} uploaded.");
                AutoUploadLog.Write($"profile upload of looked-at players: {string.Join(", ", names)}");
            }
            else
            {
                AutoUploadLog.Write($"profile upload of looked-at players failed: {result.Error}");
            }
        }
        finally
        {
            _inspectedUploadBusy = false;
        }
    }

    /// <summary>What goes online of a player met in the 10 against 10 arena: nothing of his level, gear, skills or boards (the server drops a profile that
    /// carries nothing and keeps what it knows). The name, class, faction, server and legion travel with the participant.</summary>
    internal static ProfileUpload NameOnlyProfile() =>
        new("seen", null, null, null, Array.Empty<ProfileGearUpload>(), Array.Empty<ProfileSkillUpload>(), Array.Empty<ProfileBoardUpload>());

    internal ProfilesUploadRequest? BuildProfilesUpload(string fingerprint, string? displayName, bool ownOnly = false, IReadOnlySet<string>? onlyNames = null)
    {
        if (_h._source?.Entities is not Aion2.Aion2EntityDirectory directory || directory.LocalCharacter is not { } local)
        {
            return null;
        }

        // Other players' profiles only go online when the player agreed to it (Settings / first-start wizard).
        ownOnly = ownOnly || !MeterSettings.Load().UploadOtherPlayersProfiles;
        var participants = new List<ProfileParticipantUpload>();
        void Add(int id, string name, string className, bool isSelf)
        {
            if (BuildProfileUpload(id) is { } profile)
            {
                // A player first met in the 10 against 10 arena: the game evens everybody out there, so only name, class, server and legion go online.
                profile = !isSelf && directory.MetInEqualizedArena(name) ? NameOnlyProfile() : profile;
                participants.Add(new ProfileParticipantUpload(name, className, directory.FactionOf(id) ?? "", isSelf, directory.GuildOf(id, name), profile, directory.ServerIdOf(id), CharacterIdFor(directory, name, directory.ServerIdOf(id))));
            }
        }

        string localClass = directory.ClassOf(local.CombatId) ?? Aion2.Protocol.Aion2SkillNames.ClassFromCode(local.ClassCode) ?? "";
        if (localClass.Length == 0)
        {
            return null;
        }

        Add(local.CombatId, local.Name, localClass, true);

        // Character windows of other players the local player opened (see Aion2FrameDecoder.DecodeInspect):
        // level and the full equipment with enchants, richer than what the "appeared" frame shows, so they
        // win over the seen profile of the same name.
        var inspectedNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var inspected in ownOnly ? Array.Empty<Aion2.Aion2InspectedPlayer>() : directory.InspectedPlayers())
        {
            string? inspectedClass = Aion2.Protocol.Aion2SkillNames.ClassFromCode(inspected.ClassCode);
            if (inspectedClass is null || inspected.Name == local.Name || (onlyNames is not null && !onlyNames.Contains(inspected.Name)))
            {
                continue;
            }

            inspectedNames.Add(inspected.Name);
            participants.Add(new ProfileParticipantUpload(
                inspected.Name,
                inspectedClass,
                directory.FactionOfName(inspected.Name) ?? inspected.Faction ?? "",
                false,
                inspected.Guild,
                directory.MetInEqualizedArena(inspected.Name) ? NameOnlyProfile() : new ProfileUpload(
                    "seen",
                    inspected.Level,
                    Aion2.Protocol.Aion2SkillNames.ClassIdOfCode(inspected.ClassCode),
                    Aion2.Protocol.Aion2SkillNames.ClassBitsOfCode(inspected.ClassCode),
                    inspected.Gear.Select(GearUpload).ToList(),
                    Array.Empty<ProfileSkillUpload>(),
                    Array.Empty<ProfileBoardUpload>(),
                    GearScore: inspected.GearScore > 0 ? inspected.GearScore : null,
                    Titles: inspected.Titles?.Select(t => new ProfileTitleUpload(t.Slot, t.TitleId)).ToList(),
                    Pets: inspected.Pets?.Select(k => new ProfilePetUpload(k.SpeciesId, k.Level, k.Kinds)).ToList(),
                    BoardCounts: inspected.BoardCounts?.Select(b => new ProfileBoardCountUpload(b.BoardId, b.Count)).ToList()),
                directory.ServerIdOfName(inspected.Name) ?? inspected.ServerId));
        }

        foreach (int id in ownOnly ? Array.Empty<int>() : directory.SeenProfileIds())
        {
            string? name = directory.NameFor(id);
            if (onlyNames is not null && (name is null || !onlyNames.Contains(name)))
            {
                continue;
            }

            string? className = directory.ClassOf(id)
                ?? (directory.SeenProfileOf(id) is { ClassId: int classId } ? Aion2.Protocol.Aion2SkillNames.ClassFromCode(classId * 4 + 1) : null);
            // Anonymous "Player #id" entries have no name to attach a profile to.
            if (id == local.CombatId || name is null || name.StartsWith("Player #") || className is null || inspectedNames.Contains(name))
            {
                continue;
            }

            Add(id, name, className, false);
        }

        // The other characters of the uploader's own account (the character list of the login): the basics only - class, level, faction, legion, server and
        // the character id the game's own search knows; the server fetches the rest from there. They are the uploader's own characters, so they go with the own profile.
        foreach (Aion2.AccountCharacter alt in onlyNames is not null ? Array.Empty<Aion2.AccountCharacter>() : directory.AccountCharacters())
        {
            if (alt.Name == local.Name || participants.Any(p => p.Name == alt.Name))
            {
                continue;
            }

            string? altClass = Aion2.Protocol.Aion2SkillNames.ClassFromCode(alt.ClassCode);
            if (altClass is null || alt.ServerId <= 0)
            {
                continue;
            }

            participants.Add(new ProfileParticipantUpload(
                alt.Name,
                altClass,
                alt.Faction == 2 ? "Asmodian" : "Elyos",
                false,
                alt.Legion,
                new ProfileUpload(
                    "seen",
                    alt.Level,
                    Aion2.Protocol.Aion2SkillNames.ClassIdOfCode(alt.ClassCode),
                    Aion2.Protocol.Aion2SkillNames.ClassBitsOfCode(alt.ClassCode),
                    Array.Empty<ProfileGearUpload>(),
                    Array.Empty<ProfileSkillUpload>(),
                    Array.Empty<ProfileBoardUpload>()),
                alt.ServerId,
                alt.CharacterId > 0 ? alt.CharacterId : null));
        }

        // The own legion's list of the login (frame 0x058a): the game's own record of each member's name, class, level and server - with the legion's name, so the legion's
        // page fills without anybody having to meet the members. Only with the setting for other players' profiles (ownOnly is on without it).
        if (!ownOnly && onlyNames is null)
        {
            string? ownLegion = directory.GuildOf(local.CombatId, local.Name) ?? directory.AccountLegionOf(local.Name);
            foreach (Aion2.LegionMember member in directory.LegionRoster().Take(40))
            {
                string? memberClass = Aion2.Protocol.Aion2SkillNames.ClassFromCode(member.ClassCode);
                if (memberClass is null || member.Name == local.Name || participants.Any(p => p.Name == member.Name && p.ServerId == member.ServerId))
                {
                    continue;
                }

                participants.Add(new ProfileParticipantUpload(
                    member.Name,
                    memberClass,
                    member.ServerId / 1000 == 2 ? "Asmodian" : "Elyos",
                    false,
                    ownLegion,
                    new ProfileUpload(
                        "seen",
                        member.Level > 0 ? member.Level : null,
                        Aion2.Protocol.Aion2SkillNames.ClassIdOfCode(member.ClassCode),
                        Aion2.Protocol.Aion2SkillNames.ClassBitsOfCode(member.ClassCode),
                        Array.Empty<ProfileGearUpload>(),
                        Array.Empty<ProfileSkillUpload>(),
                        Array.Empty<ProfileBoardUpload>(),
                        CombatPower: member.CombatPower is > 0 and not 397228 ? member.CombatPower : null,
                        ItemLevel: member.ItemLevel > 0 ? member.ItemLevel : null),
                    member.ServerId,
                    member.CharacterId > 0 ? member.CharacterId : null));
            }
        }

        return participants.Count == 0
            ? null
            : new ProfilesUploadRequest(AppVersion.Text, fingerprint, displayName, participants.Take(60).ToList(), ServerId: Aion2OwnServerId(), GameServer: Aion2GameServerAddress());
    }

    internal async void OnUploadLastRunClicked(object sender, RoutedEventArgs e) => await CrashLog.GuardAsync("OnUploadLastRunClicked", () => OnUploadLastRunClickedCore(sender, e));

    private async Task OnUploadLastRunClickedCore(object sender, RoutedEventArgs e)
    {
        if (!PrivacyConsent.EnsureForUploadSwitch(_h.OwnerWindow))
        {
            return;
        }

        // The full, unfiltered set, not whatever the dropdown happens to be showing under an
        // active search right now (see _mobBossEntries's own remarks) - a stale search must never
        // silently shrink how many fights _h uploads.
        var targetIds = _h._mobBossEntries.Select(entry => entry.TargetId).ToList();

        if (targetIds.Count == 0)
        {
            ShowUploadStatus("No boss fights recorded since the last Clear.");
            return;
        }

        if (_h.ResolveServerIdentity() is not (string fingerprint, var displayName))
        {
            ShowUploadStatus(ServerNotIdentified);
            return;
        }

        ShowUploadStatus($"Uploading {targetIds.Count} boss fight(s)...");
        int uploaded = 0;
        string? lastError = null;
        bool first = true;
        foreach (int targetId in targetIds)
        {
            // A big replay can surface dozens of distinct bosses/mobs at once -
            // found live when a real batch _h size tripped the backend's own upload rate limit
            // (see Backend/src/server.ts). A small gap between requests keeps even a very large
            // batch comfortably under it instead of firing every request back-to-back.
            if (!first)
            {
                await Task.Delay(100);
            }
            first = false;

            // Full history, not whatever specific run happened to be selected in the UI before
            // _h ran - "upload every boss since Clear" means every kill of each one, combined.
            var payload = BuildWholeFight(targetId, fingerprint, displayName);
            if (payload is null)
            {
                continue;
            }

            UploadResult result = await SendEncounter(payload);

            _h.NoteEncounterLink(payload, result);
            if (result.Success)
            {
                uploaded++;
            }
            else
            {
                lastError = result.Error;
            }
        }

        ShowUploadStatus(uploaded > 0
            ? $"Uploaded {uploaded} of {targetIds.Count} boss fight(s)."
            : $"Upload failed: {lastError}");
    }

    internal void ShowUploadStatus(string message)
    {
    }

    /// <summary>The id to read a row's guild and profile under: the own character's row may carry an
    /// older object id than the one the game currently knows it by.</summary>
    /// <summary>The game's permanent character id of a player for the upload (a hint for the website to recognise a renamed character), null when no player list named him.</summary>
    internal static int? CharacterIdFor(Aion2.Aion2EntityDirectory? directory, string name, int? serverId) =>
        directory is not null && serverId is int server && directory.CharacterIdOf(name, server) is > 0 and int id ? id : null;

    /// <summary>The Odyle energy of the logged-in character (from the ticket list) and the Odyle energy items of its inventory and storages as far as the meter knows them; null when it knows nothing.</summary>
    internal static ProfileOdyleUpload? BuildOdyleUpload(string name)
    {
        Aion2.TicketCharacter? ticketed = Aion2.Aion2Tickets.Snapshot().FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase) && c.Tickets.Count > 0);
        Aion2.TicketValue? energy = ticketed is not null && Aion2.Aion2Tickets.OdyleSeenThisRun(name) && ticketed.Tickets.TryGetValue(Aion2.Aion2Tickets.OdyleId, out Aion2.TicketValue value) ? value : null;
        List<ProfileOdyleStackUpload> stacks = Aion2.Aion2Stock.OdyleStacks().Select(x => new ProfileOdyleStackUpload(x.Item, x.Quantity, (int)x.Place, x.ExpiresMs, Aion2.Aion2Stock.OdyleUnitOf(x.Item))).ToList();
        if (energy is null && stacks.Count == 0 && !Aion2.Aion2Stock.HasData)
        {
            return null;
        }

        return new ProfileOdyleUpload(energy?.Count, energy?.Bonus, stacks, energy is not null && Aion2.Aion2Stock.HasData);
    }

    /// <summary>The Odyle energy or an Odyle item changed (a login, loot, a pick-up, a use): the own profile goes online again a few seconds later.</summary>
    internal void NoteOdyleChanged()
    {
        if (_h._source?.Entities is not Aion2.Aion2EntityDirectory { LocalCharacter: { } own })
        {
            return;
        }

        // The login frame with the inventory comes a few seconds BEFORE the record that names the character (measured: 5 s, 2026-12-01): until that record is
        // there the character is still the one logged in before, and what the stock holds belongs to the next one. It is written down under no name then, and
        // again when the record arrives (CharacterChanged). A stock that stays newer than the record for 20 s means the record came first.
        if (Aion2.Aion2Stock.SnapshotAt is DateTime snapshotAt && snapshotAt > own.ReceivedAt && DateTime.Now - snapshotAt < TimeSpan.FromSeconds(20))
        {
            return;
        }

        Aion2.Aion2Stones.Capture(own.Name); // the Enhance Stones of _h character, for the checklist
        Aion2.Aion2Coins.Capture(own.Name); // its coins of the shops (kept here, not uploaded)
        Aion2.Aion2CubeKeys.Capture(own.Name); // its Hidden Cube keys
        Aion2.Aion2OdyleItems.Capture(own.Name); // the Odyle energy in its items
        Aion2.Aion2Kinah.Capture(own.Name); // and its Kinah, bound and unbound, for the checklist
        ProfileOdyleUpload? odyle = BuildOdyleUpload(own.Name);
        string signature = odyle is null ? "" : $"{odyle.Count}/{odyle.Bonus}/{odyle.Complete}/" + string.Join(",", odyle.Stacks.Select(x => $"{x.Item}:{x.Quantity}:{x.Place}:{x.ExpiresMs}"));
        if (signature == _odyleSignature)
        {
            return;
        }

        _odyleSignature = signature;
        _h.Dispatcher.BeginInvoke(new Action(() => ScheduleOwnProfileUpload(3)));
    }

    internal int ProfileIdOf(PlayerRow row) =>
        _h._source?.Entities is Aion2.Aion2EntityDirectory { LocalCharacter: { } own } && row.Name == own.Name
            ? own.CombatId
            : row.ObjectId;

    /// <summary>The Aion 2 character profile to attach to a participant: the full own record for the
    /// local player (also when it was restored from disk), what the "player appeared" frame showed
    /// for everyone else; null when there is nothing to say (no frame seen).</summary>
    internal ProfileUpload? BuildProfileUpload(int objectId)
    {
        if (_h._source?.Entities is not Aion2.Aion2EntityDirectory directory)
        {
            return null;
        }

        if (directory.IsLocalPlayer(objectId))
        {
            // Only a record the game sent in _h session, for _h very name. What was read back from the file of an
            // earlier session (maybe another character's) goes nowhere until the game sends the real one.
            if (directory.LocalCharacter is not { Restored: false } live
                || directory.LoginPending // the lists of a login that its record has not named yet are another character's
                || !string.Equals(live.Name, directory.NameFor(objectId), StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            Aion2CharacterInfo character = live;
            int code = character.ClassCode;
            // The own entry of the legion list (login): the game's own combat power and item level, newer than what NC's page shows.
            Aion2.LegionMember? ownLegionStats = directory.LegionRoster().FirstOrDefault(m => string.Equals(m.Name, live.Name, StringComparison.OrdinalIgnoreCase));
            bool known = Aion2.Protocol.Aion2SkillNames.ClassIdOfCode(code) is >= 1 and <= 8;
            return new ProfileUpload(
                "self",
                character.Level,
                known ? Aion2.Protocol.Aion2SkillNames.ClassIdOfCode(code) : null,
                known ? Aion2.Protocol.Aion2SkillNames.ClassBitsOfCode(code) : null,
                directory.LocalEquipment.Select(GearUpload).ToList(),
                directory.LocalSkills.Select(s => new ProfileSkillUpload(s.SkillId, s.Level, s.BaseLevel, s.Stigma, s.Equipped, s.Stones)).ToList(),
                directory.LocalDaevanion.Select(b => new ProfileBoardUpload(b.BoardId, b.NodeIds.ToList())).ToList(),
                directory.LocalSpecies.Select(k => new ProfileSpeciesUpload(k.SpeciesId, k.Level, k.Progress,
                    k.Effects.Select(e => new ProfileSpeciesEffectUpload(e.Page, e.Slot, e.StatId, e.Value, e.Kind)).ToList())).ToList(),
                Titles: directory.LocalTitles.Select(t => new ProfileTitleUpload(t.Slot, t.TitleId)).ToList(),
                Pets: directory.LocalPets.Select(k => new ProfilePetUpload(k.SpeciesId, k.Level, k.Kinds)).ToList(),
                Attributes: directory.LocalAttributes,
                WingId: directory.LocalWing?.WingId,
                WingSkinId: directory.LocalWing is { SkinId: > 0 } wing ? wing.SkinId : null,
                ActivePet: directory.LocalActivePet,
                ActivePetLevel: directory.LocalActivePet is > 0 and int activePet
                    ? directory.LocalPetStates.Where(p => p.PetId == activePet).Select(p => (int?)p.Level).FirstOrDefault()
                    : null,
                Presets: directory.LocalPresets.Select(x => new ProfilePresetUpload(x.Index, x.Active, x.SeenAt.ToUniversalTime(),
                    x.Skills.Select(k => new ProfileSkillUpload(k.SkillId, k.Level, k.BaseLevel, k.Stigma, k.Equipped, k.Stones)).ToList())).ToList(),
                AccountKey: directory.AccountKeyHash(),
                Ranks: directory.OwnRanks().Select(r => new ProfileRankUpload(r.Type, r.Scope, r.Entry.Rank, r.Entry.Points, r.Entry.Change, r.Entry.Grade, r.Entry.StatsJson.Length is > 0 and <= 300 ? r.Entry.StatsJson : null, r.At.ToUniversalTime())).ToList() is { Count: > 0 } ranks ? ranks : null,
                Pantheon: directory.LocalPantheon is { } pantheon && (pantheon.Presets.Count > 0 || pantheon.Owned.Count > 0)
                    ? new ProfilePantheonUpload(
                        pantheon.Presets.OrderBy(x => x.Key).Select(x => new ProfilePantheonPresetUpload(x.Key, x.Value.Select(k => new ProfilePantheonSlotUpload(k.Slot, k.Id)).ToList())).ToList(),
                        pantheon.Owned)
                    : null,
                CombatPower: ownLegionStats?.CombatPower is > 0 and not 397228 ? ownLegionStats.CombatPower : null,
                ItemLevel: ownLegionStats?.ItemLevel is > 0 ? ownLegionStats.ItemLevel : null,
                Odyle: BuildOdyleUpload(live.Name),
                ActionBars: directory.LocalActionBars is { } bars
                    ? new ProfileActionBarsUpload(bars.Pages.OrderBy(x => x.Key).Select(x => new ProfileActionPageUpload(x.Key, x.Value.Select(k => new ProfileActionSlotUpload(k.Slot, k.SkillId, k.Fallbacks)).ToList(),
                        directory.LocalMacros is { } macros && macros.TryGetValue(x.Key, out var steps) ? steps.Select(m => new ProfileMacroStepUpload(m.Slot, m.DelayMs)).ToList() : null)).ToList())
                    : null);
        }

        // A character window the local player opened for _h player: level and the full equipment with
        // enchants, richer than the "appeared" frame below.
        if (directory.NameFor(objectId) is string windowName
            && directory.InspectedPlayers().FirstOrDefault(p => p.Name == windowName) is { } window)
        {
            return new ProfileUpload(
                "seen",
                window.Level,
                Aion2.Protocol.Aion2SkillNames.ClassIdOfCode(window.ClassCode),
                Aion2.Protocol.Aion2SkillNames.ClassBitsOfCode(window.ClassCode),
                window.Gear.Select(GearUpload).ToList(),
                Array.Empty<ProfileSkillUpload>(),
                Array.Empty<ProfileBoardUpload>(),
                GearScore: window.GearScore > 0 ? window.GearScore : null,
                Titles: window.Titles?.Select(t => new ProfileTitleUpload(t.Slot, t.TitleId)).ToList(),
                Pets: window.Pets?.Select(k => new ProfilePetUpload(k.SpeciesId, k.Level, k.Kinds)).ToList(),
                BoardCounts: window.BoardCounts?.Select(b => new ProfileBoardCountUpload(b.BoardId, b.Count)).ToList());
        }

        if (directory.SeenProfileOf(objectId) is { } seen)
        {
            return new ProfileUpload(
                "seen",
                null,
                seen.ClassId,
                seen.ClassBits,
                seen.Gear.Select(GearUpload).ToList(),
                Array.Empty<ProfileSkillUpload>(),
                Array.Empty<ProfileBoardUpload>());
        }

        return null;
    }
}
