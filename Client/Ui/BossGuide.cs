using System.IO;
using System.Text.Json;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;

namespace AionDPS.Ui;

/// <summary><see cref="ImpactMs"/>: how long after the begin of the cast its first damage lands (0 = not known); <see cref="LastsMs"/>: the same for a second wave.</summary>
public sealed record GuideMechanic(string Id, int[] Codes, string Severity, int ImpactMs = 0, int LastsMs = 0);

/// <summary>
/// One rule for what follows a mechanic: it fits while the boss's hit points are in [<see cref="MinHp"/>, <see cref="MaxHp"/>) and the mechanics of <see cref="Within"/> / <see cref="After"/> began
/// at most / at least that many seconds before this one is due, and those of <see cref="Seen"/> came in this fight. Counted from the begin of the mechanic before, or of the one named in <see cref="Since"/>; <see cref="Retries"/> times
/// <see cref="RetryMs"/> later it may still come. <see cref="Key"/>: whose rules go on from here when that is not the mechanic itself.
/// </summary>
public sealed record GuideNext(string Mechanic, int OffsetMs, string Key, string? Since, int MinHp, int MaxHp, IReadOnlyDictionary<string, int> Within, IReadOnlyDictionary<string, int> After, string[] Seen,
    int RetryMs, int Retries, bool Likely);

public sealed record GuideGate(int HpPercent, string Mechanic);

public sealed record BossGuide(string Id, int[] NpcIds, GuideMechanic[] Mechanics, GuideGate[] Gates, IReadOnlyDictionary<string, GuideNext[]> Next);

/// <summary>One line of the forecast under the boss cast bar: what comes next, with a countdown (<see cref="SecondsLeft"/>) or the hit points it is tied to (<see cref="Badge"/>).</summary>
public sealed record ForecastRowData(string Title, string Action, string Badge, double? SecondsLeft, bool Wipe, bool Likely = false)
{
    /// <summary>The countdown in whole seconds, rounded up: 0 only when the time is really over.</summary>
    public int? WholeSeconds => SecondsLeft is double s ? (int)Math.Ceiling(s) : null;
}

/// <summary>The boss guides of assets/aion2/bosses/boss_guides.json: the skill ids of a boss named as mechanics.</summary>
public static class BossGuides
{
    private static IReadOnlyList<BossGuide>? _cache;

    public static void Reload() => _cache = null;

    public static IReadOnlyList<BossGuide> All => _cache ??= Load();

    public static BossGuide? For(int? npcId) => npcId is int id ? All.FirstOrDefault(g => g.NpcIds.Contains(id)) : null;

    /// <summary>
    /// The guide of the boss that made a cast: by its monster id, and when the meter does not know that id (it started after the boss appeared, as after a restart in the middle of
    /// the fight) by the skill itself, because a guided boss's skill ids belong to it alone. A player's cast never counts.
    /// </summary>
    public static BossGuide? ForCast(Aion2EntityDirectory dir, int actor, int skillId)
    {
        if (dir.IsKnownPlayer(actor))
        {
            return null;
        }

        return For(dir.NpcIdOf(actor)) ?? All.FirstOrDefault(g => g.Mechanics.Any(m => m.Codes.Contains(skillId)));
    }

    public static GuideMechanic? MechanicOf(BossGuide guide, int skillId) => guide.Mechanics.FirstOrDefault(m => m.Codes.Contains(skillId));

    public static string Title(BossGuide g, string mechanic, string? language = null) => Text($"Guide.{g.Id}.{mechanic}.T", language);

    public static string Action(BossGuide g, string mechanic, string? language = null) => Text($"Guide.{g.Id}.{mechanic}.A", language);

    /// <summary>A text of the guide in the program's language, or in the one asked for.</summary>
    private static string Text(string key, string? language) => LocalizationManager.Instance.In(key, language ?? LocalizationManager.Instance.Language);

    private static IReadOnlyList<BossGuide> Load()
    {
        var list = new List<BossGuide>();
        try
        {
            string path = AssetStore.Path("aion2", "bosses", "boss_guides.json");
            if (!File.Exists(path))
            {
                return list;
            }

            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonElement b in doc.RootElement.GetProperty("bosses").EnumerateArray())
            {
                var mechanics = b.GetProperty("mechanics").EnumerateArray()
                    .Select(m => new GuideMechanic(m.GetProperty("id").GetString()!, Ints(m.GetProperty("codes")), m.GetProperty("severity").GetString() ?? "dodge",
                        m.TryGetProperty("impactMs", out JsonElement impact) ? impact.GetInt32() : 0, m.TryGetProperty("lastsMs", out JsonElement lasts) ? lasts.GetInt32() : 0)).ToArray();
                var gates = b.GetProperty("hpGates").EnumerateArray().Select(g => new GuideGate(g.GetProperty("hpPercent").GetInt32(), g.GetProperty("mechanic").GetString()!)).ToArray();
                var next = b.GetProperty("next").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(ReadNext).ToArray());
                list.Add(new BossGuide(b.GetProperty("id").GetString()!, Ints(b.GetProperty("npcIds")), mechanics, gates, next));
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // a missing or broken file: the bar works without the guide
        }

        return list;
    }

    private static GuideNext ReadNext(JsonElement e)
    {
        int Number(string name, int otherwise) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : otherwise;
        string? Word(string name) => e.TryGetProperty(name, out JsonElement v) ? v.GetString() : null;
        IReadOnlyDictionary<string, int> Seconds(string name) => e.TryGetProperty(name, out JsonElement v) ? v.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32()) : new Dictionary<string, int>();
        string mechanic = e.GetProperty("mechanic").GetString()!;
        return new GuideNext(mechanic, e.GetProperty("offsetMs").GetInt32(), Word("key") ?? mechanic, Word("since"), Number("minHp", 0), Number("maxHp", 101), Seconds("within"), Seconds("after"),
            e.TryGetProperty("seen", out JsonElement seen) ? seen.EnumerateArray().Select(x => x.GetString()!).ToArray() : Array.Empty<string>(),
            Number("retryMs", 0), Number("retries", 0), e.TryGetProperty("likely", out JsonElement likely) && likely.GetBoolean());
    }

    private static int[] Ints(JsonElement array) => array.EnumerateArray().Select(e => e.GetInt32()).ToArray();
}

/// <summary>
/// Remembers what a boss did in this fight and says what comes next: from its last mechanic the guide's rules are followed forward, with the hit points it has now, so the forecast
/// turns by itself when a threshold falls. Runs on the UI thread, fed by each refresh of the overlay.
/// </summary>
public static class BossForecast
{
    private static readonly HashSet<string> Seen = new();
    /// <summary>When each mechanic (or skill without a name) of this fight began last, and the one that began last of all.</summary>
    private static readonly Dictionary<string, DateTime> Began = new();
    private static (string Key, DateTime At, double Hp)? _last;
    private static int _epoch = -1;
    private static int _boss = -1;
    private static BossGuide? _bossGuide;
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan NewFight = TimeSpan.FromSeconds(60);
    private const int MostRows = 3;
    private const int BurstSize = 4;

    /// <summary>A mechanic the boss was seen to cast (what the guide names), for the lines "just done" and "going on now" of the guide overlay.</summary>
    private sealed record Happened(string Mechanic, BossGuide Guide, DateTime Start, DateTime End, DateTime? Impact, DateTime Lasts)
    {
        /// <summary>Over when the cast has ended and its damage has landed, whichever is later.</summary>
        public DateTime Over { get; } = Lasts > End + AfterCast ? Lasts : End + AfterCast;
    }

    private static readonly TimeSpan AfterCast = TimeSpan.FromMilliseconds(600);

    private static readonly List<Happened> Recent = new();

    /// <summary>
    /// The guide overlay's lines: the mechanic done before, the one going on now and the next three (the coming ones of the boss's pattern, the hit-point one last).
    /// Empty outside a fight with a guided boss.
    /// </summary>
    public static IReadOnlyList<GuideEntry> BuildGuide(Aion2EntityDirectory dir, DateTime now)
    {
        var coming = Build(dir, now, 4);
        var result = new List<GuideEntry>();
        if (coming.Count == 0 && Recent.Count == 0)
        {
            return result;
        }

        Happened? going = Recent.LastOrDefault(r => r.Start <= now && now <= r.Over);
        // Ludra's Bingo: the guide names the mechanic only. It does not read or show the safe floor tile that the server announces. NCsoft's Player Support
        // answered on 2026-12-01 that showing it would give players hidden information and fall under the rules on unauthorized programs (AION 2 Operation Policies).
        Happened? before = Recent.LastOrDefault(r => r != going && r.End <= now);
        ForecastRowData Row(Happened h, double? impact) => new(BossGuides.Title(h.Guide, h.Mechanic), BossGuides.Action(h.Guide, h.Mechanic), "", impact, Severity(h.Guide, h.Mechanic));
        if (before is not null)
        {
            result.Add(new GuideEntry(Row(before, null), GuideKind.Past));
        }

        if (going is not null)
        {
            result.Add(new GuideEntry(Row(going, going.Impact is { } hit && hit > now ? (hit - now).TotalSeconds : null), GuideKind.Now));
        }

        foreach (ForecastRowData next in coming.Take(3))
        {
            result.Add(new GuideEntry(next, GuideKind.Next));
        }

        return result;
    }

    /// <summary>What comes next for the boss that was seen casting (empty: no boss with a guide in this fight).</summary>
    public static IReadOnlyList<ForecastRowData> Build(Aion2EntityDirectory dir, DateTime now, int mostRows = MostRows)
    {
        if (dir.ZoneEpoch != _epoch)
        {
            _epoch = dir.ZoneEpoch;
            Forget();
            Seen.Clear();
            _boss = -1;
        }

        var seenCasts = dir.Combat.Casts(now, TimeSpan.FromSeconds(2)).ToList();
        // When a fight ends in a wipe, the server sends every cast of the boss at one instant (seen on a Ludra Easy recording: six or more with the same start). They are no
        // real casts: they are dropped, and what was announced is forgotten.
        var burstStarts = seenCasts.Where(v => BossGuides.ForCast(dir, v.Notice.Actor, v.Notice.SkillId) is not null)
            .GroupBy(v => v.Notice.Start.Ticks).Where(g => g.Count() >= BurstSize).Select(g => g.Key).ToHashSet();
        if (burstStarts.Count > 0)
        {
            Forget();
        }

        foreach (CastView view in seenCasts.OrderBy(v => v.Notice.Start))
        {
            CastNotice cast = view.Notice;
            if (burstStarts.Contains(cast.Start.Ticks))
            {
                continue;
            }

            if (BossGuides.ForCast(dir, cast.Actor, cast.SkillId) is not { } guide)
            {
                continue;
            }

            if (cast.Actor != _boss)
            {
                Forget();
            }

            _boss = cast.Actor;
            _bossGuide = guide;
            if (!Seen.Add($"{cast.Actor}:{cast.SkillId}:{cast.Start.Ticks}"))
            {
                continue;
            }

            double hp = HpExact(dir, cast.Actor) ?? 100;
            if (_last is { } before && (cast.Start - before.At > NewFight || hp > before.Hp + 15))
            {
                Forget(); // the next attempt: what the boss did in the one before says nothing about this one
            }

            string key = cast.SkillId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (BossGuides.MechanicOf(guide, cast.SkillId) is { } happened)
            {
                key = happened.Id;
                Recent.Add(new Happened(happened.Id, guide, cast.Start, cast.End, happened.ImpactMs > 0 ? cast.Start.AddMilliseconds(happened.ImpactMs) : null,
                    cast.Start.AddMilliseconds(Math.Max(happened.ImpactMs, happened.LastsMs))));
                if (Recent.Count > 20)
                {
                    Recent.RemoveAt(0);
                }
            }

            Began[key] = cast.Start;
            _last = (key, cast.Start, hp);
        }

        if (Seen.Count > 2000)
        {
            Seen.Clear();
        }

        var rows = new List<ForecastRowData>();
        BossGuide? current = _boss >= 0 ? BossGuides.For(dir.NpcIdOf(_boss)) ?? _bossGuide : null;
        if (current is null || (_boss >= 0 && dir.HitPoints.Latest(_boss)?.Hp <= 0))
        {
            Forget();
            return rows;
        }

        foreach (Coming c in Follow(current, HpExact(dir, _boss) ?? 100, now, mostRows - 1))
        {
            rows.Add(new ForecastRowData(BossGuides.Title(current, c.Mechanic), BossGuides.Action(current, c.Mechanic), "", Math.Max(0, (c.Due - now).TotalSeconds), Severity(current, c.Mechanic), c.Likely));
        }

        if (HpPercent(dir, _boss) is int pct)
        {
            GuideGate? gate = current.Gates.Where(g => g.HpPercent < pct).OrderByDescending(g => g.HpPercent).FirstOrDefault();
            if (gate is not null && rows.All(r => r.Title != BossGuides.Title(current, gate.Mechanic)))
            {
                rows.Add(new ForecastRowData(BossGuides.Title(current, gate.Mechanic), BossGuides.Action(current, gate.Mechanic),
                    string.Format(LocalizationManager.Instance["Combat.Forecast.AtHp"], gate.HpPercent), null, Severity(current, gate.Mechanic)));
            }
        }

        return rows;
    }

    private sealed record Coming(string Mechanic, DateTime Due, bool Likely);

    /// <summary>
    /// Follows the rules from the last mechanic on. The first step is as sure as its rule; a later one is only probable when it hangs on hit points that will have changed by then or
    /// follows one that was probable itself.
    /// </summary>
    private static List<Coming> Follow(BossGuide guide, double hp, DateTime now, int most)
    {
        var coming = new List<Coming>();
        if (_last is not { } last)
        {
            return coming;
        }

        var began = new Dictionary<string, DateTime>(Began);
        string key = last.Key;
        DateTime at = last.At;
        bool likely = false;
        while (coming.Count < most && guide.Next.TryGetValue(key, out GuideNext[]? rules))
        {
            GuideNext? fits = null;
            DateTime due = default;
            foreach (GuideNext rule in rules)
            {
                due = (rule.Since is { } since && began.TryGetValue(since, out DateTime anchor) ? anchor : at).AddMilliseconds(rule.OffsetMs);
                if (due < at)
                {
                    due = at;
                }

                double Ago(string mechanic) => began.TryGetValue(mechanic, out DateTime b) ? (due - b).TotalSeconds : double.MaxValue;
                if (hp >= rule.MinHp && hp < rule.MaxHp && rule.Within.All(w => Ago(w.Key) <= w.Value) && rule.After.All(a => Ago(a.Key) >= a.Value) && rule.Seen.All(began.ContainsKey))
                {
                    fits = rule;
                    break;
                }
            }

            if (fits is null)
            {
                break;
            }

            for (int i = 0; coming.Count == 0 && i < fits.Retries && now > due; i++)
            {
                due = due.AddMilliseconds(fits.RetryMs); // it did not come at the first moment: the next one
            }

            if (coming.Count == 0 && now - due > Late)
            {
                break; // it did not come at all: better no forecast than a wrong one
            }

            likely |= fits.Likely || (coming.Count > 0 && (fits.MinHp > 0 || fits.MaxHp <= 100));
            coming.Add(new Coming(fits.Mechanic, due, likely));
            key = fits.Key;
            at = due;
            began[key] = due;
        }

        return coming;
    }

    /// <summary>Starts over as if no fight had been seen (the checks).</summary>
    internal static void Reset()
    {
        Forget();
        Seen.Clear();
        _boss = _epoch = -1;
    }

    private static void Forget()
    {
        Began.Clear();
        Recent.Clear();
        _last = null;
    }

    private static bool Severity(BossGuide g, string mechanic) => g.Mechanics.FirstOrDefault(m => m.Id == mechanic)?.Severity == "wipe";

    private static int? HpPercent(Aion2EntityDirectory dir, int boss) => HpExact(dir, boss) is double hp ? (int)Math.Round(hp) : null;

    private static double? HpExact(Aion2EntityDirectory dir, int boss)
    {
        long max = Aion2BossHp.RealMax(dir, boss) ?? 0;
        return dir.HitPoints.Latest(boss)?.Hp is long hp && max > 0 ? Math.Clamp(100.0 * hp / max, 0, 100) : null;
    }
}
