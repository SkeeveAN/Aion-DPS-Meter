using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat.Sources;
using AionDPS.History;

namespace AionDPS.Combat;

/// <summary>The page "fights": real key presses out of the game's cast notices, effects per player and on the boss, a fight worked out from its stay, best times, and a stay that comes back whole from a file.</summary>
public static class SelfCheckFights
{
    private const int You = 1, Healer = 2, Third = 3, Boss = 100, Add = 101, Nest = 610044;

    private static readonly DateTime T0 = new(2026, 12, 27, 20, 0, 0);

    public static bool Run()
    {
        Console.WriteLine("[selftest] Fights (presses, effects, one fight, how hard an instance is, best times, files):");
        return Presses() & Effects() & Fight() & Difficulty() & Records() & File();
    }

    private static DateTime At(double seconds) => T0.AddSeconds(seconds);

    private static bool Presses()
    {
        // 17xx = Cleric: 17040000 a skill, 17000010 the dodge, 17710000 a passive, 2020101 a potion, 9100001 the godstone, 17410041 an aura that reports itself, 1605306 the plain attack
        (int, PressKind?)[] kinds =
        {
            (17040000, PressKind.Skill), (17042351, PressKind.Skill), (17040007, null), (17410041, null), (17000010, PressKind.Dodge), (17000007, null), (17710000, PressKind.Passive),
            (17712351, PressKind.Passive), (2020101, PressKind.Consumable), (9100001, PressKind.Passive), (1605306, null), (301, null), (4900701, PressKind.Skill),
        };
        // every class: a skill that is pressed, and a part or an aura of the class the game sets off by itself
        (int, PressKind?)[] classes =
        {
            (11280450, PressKind.Skill), (11280057, null), (12240340, PressKind.Skill), (12240007, null), (13352450, PressKind.Skill), (13350008, null), (14012353, PressKind.Skill), (14010064, null),
            (15011450, PressKind.Skill), (15280152, null), (16302350, PressKind.Skill), (16300002, null), (16370001, null), (17370450, PressKind.Skill), (17370051, null), (17410031, null),
            (18300350, PressKind.Skill), (18300051, null), (18190031, null), (18190040, PressKind.Skill), (19310020, PressKind.Skill), (19310021, null), (19330001, null), (19090001, null),
            (19000100, PressKind.Dodge), (19000002, null),
        };
        kinds = kinds.Concat(classes).ToArray();
        string[] wrong = kinds.Where(k => SkillPresses.KindOf(k.Item1) != k.Item2).Select(k => $"{k.Item1} is {SkillPresses.KindOf(k.Item1)?.ToString() ?? "nothing"}").ToArray();
        Console.WriteLine($"  -> what a cast notice stands for: skill, dodge, potion, passive or nothing{(wrong.Length > 0 ? " (" + string.Join(", ", wrong) + ")" : "")}: {wrong.Length == 0}");

        // a real chain of the game's table with its window
        int first = 0, next = 0, window = 0;
        for (int family = 1701; family < 1800 && first == 0; family++)
        {
            if (Aion2SkillChains.After(family * 10000) is { Count: > 0 } follow && SkillPresses.KindOf(family * 10000) == PressKind.Skill && SkillPresses.KindOf(follow[0].Next) == PressKind.Skill)
            {
                (first, next, window) = (family * 10000, follow[0].Next, follow[0].WindowMs);
            }
        }

        double late = window / 1000.0 + 1;
        var uses = new List<SkillUse>
        {
            new(At(0), You, first), new(At(0.4), You, first + 1), // two parts of one press
            new(At(1), You, next), new(At(1.1), You, 17710000), new(At(2), Healer, first),
            new(At(10), You, first), new(At(10 + late), You, next), // too late: the chain is missed
        };
        var hits = new List<DamageEvent> { new(At(0.2), You, Boss, 700, false, "x", SkillId: first), new(At(2.5), You, Boss, 300, false, "x", SkillId: first), new(At(9), You, Boss, 50, false, "x", SkillId: first) };
        List<SkillPress> presses = SkillPresses.Of(uses, You, T0, At(60), hits);
        List<SkillPress> skills = presses.Where(p => p.Kind == PressKind.Skill).ToList();
        bool one = first > 0 && skills.Count == 4 && presses.Count == 5 && skills[0].Number == 1 && skills[2].Number == 2 && skills[2].OfTotal == 2;
        bool damage = skills.Count == 4 && skills[0].Damage == 1000 && skills[2].Damage == 0;
        bool chain = skills.Count == 4 && skills[0].Chain is { After: { } after } && Math.Abs(after - 1) < 0.01 && skills[2].Chain is { After: null } missed && missed.SkillId == next;
        Console.WriteLine($"  -> two parts of one press count once, other players' and passive ones apart; a use has the damage of its three seconds: {one && damage}");
        Console.WriteLine($"  -> a follow-up within its window makes the chain, a late one misses it: {chain}");

        var pauses = SkillPresses.Pauses(presses, new[] { (0.0, 60.0) }, Array.Empty<(double, double)>());
        var dead = SkillPresses.Pauses(presses, new[] { (0.0, 60.0) }, new[] { (5.0, 6.0) });
        bool pause = pauses.Count == 2 && Math.Abs(pauses[0].Start - 1) < 0.01 && Math.Abs(pauses[0].End - 10) < 0.01 && dead.Count == 1;
        Console.WriteLine($"  -> pauses without a press, none while dead or out of sight: {pause}");
        return wrong.Length == 0 && one && damage && chain && pause;
    }

    /// <summary>An effect the game lists as a buff, and one it lists as a debuff.</summary>
    private static (int Buff, int Debuff) EffectIds()
    {
        int buff = 0, debuff = 0;
        for (int id = 17010000; id < 17600000 && (buff == 0 || debuff == 0); id += 10000)
        {
            if (FightEffects.IsNameless(id) || Aion2Artwork.IsPassiveEffect(id))
            {
                continue;
            }

            if (buff == 0 && Aion2Artwork.IsBeneficialEffect(id))
            {
                buff = id;
            }
            else if (debuff == 0 && Aion2Artwork.IsDebuffEffect(id))
            {
                debuff = id;
            }
        }

        return (buff, debuff);
    }

    private static bool Effects()
    {
        (int buff, int debuff) = EffectIds();
        int[] players = { You, Healer, Third };
        var extras = new FightExtras(Array.Empty<SkillUse>(), new[]
        {
            new BuffEvent(At(-5), BuffKind.On, You, 1, buff, Healer, -1), // before the fight, taken off at 50 s
            new BuffEvent(At(40), BuffKind.On, You, 2, buff, You, 20_000), // from yourself, ends by its time at 60 s
            new BuffEvent(At(50), BuffKind.End, You, 1, 0, 0, 0),
            new BuffEvent(At(10), BuffKind.On, You, 3, debuff, Boss, 30_000), new BuffEvent(At(20), BuffKind.End, You, 3, 0, 0, 0), // cleansed after 10 s
            new BuffEvent(At(10), BuffKind.On, Healer, 3, debuff, Boss, 30_000), // the same number on someone else is another effect
            new BuffEvent(At(0), BuffKind.On, Boss, 7, debuff, You, 10_000), new BuffEvent(At(8), BuffKind.Renewed, Boss, 7, debuff, You, 10_000), new BuffEvent(At(30), BuffKind.On, Boss, 7, debuff, Third, 10_000),
            new BuffEvent(At(0), BuffKind.On, You, 9, 23, You, -1), // a marker without a name
        }, Array.Empty<StaggerEvent>(), new Dictionary<int, string>());
        List<EffectRow> good = FightEffects.Buffs(extras, You, players, T0, At(100)), bad = FightEffects.Debuffs(extras, You, players, T0, At(100)), boss = FightEffects.OnBoss(extras, Boss, players, T0, At(100));
        bool helpful = buff > 0 && good.Count == 1 && Near(good[0].Uptime, 60) && Near(good[0].Beside, 20) && good[0].Givers.SequenceEqual(new[] { Healer, You }) && good[0].Spans.Count == 1;
        bool harmful = debuff > 0 && bad.Count == 1 && Near(bad[0].Uptime, 10) && Near(bad[0].Beside, 30) && bad[0].Givers.SequenceEqual(new[] { Boss });
        bool onBoss = boss.Count == 1 && Near(boss[0].Uptime, 28) && boss[0].Spans.Count == 2 && boss[0].Givers.SequenceEqual(new[] { You, Third });
        Console.WriteLine($"  -> a buff of two givers is one bar, with the share of the own one and the givers in order: {helpful}");
        Console.WriteLine($"  -> a debuff counts for the player who had it, until it was taken off, with the group's beside it: {harmful}");
        Console.WriteLine($"  -> what the group put on the boss, renewed or from someone else: {onBoss}");
        // the game's own name of an effect with its skill beside it; two effects of one skill are two rows when it is known which was which, and the file keeps that
        var named = new FightExtras(Array.Empty<SkillUse>(), new[]
        {
            new BuffEvent(At(0), BuffKind.On, Boss, 1, 14050000, You, 10_000, 1),
            new BuffEvent(At(0), BuffKind.On, You, 2, 15160020, You, 10_000, 1), new BuffEvent(At(0), BuffKind.On, You, 3, 15160020, You, 20_000, 2), new BuffEvent(At(0), BuffKind.On, Healer, 4, 15160020, Healer, 20_000),
        }, Array.Empty<StaggerEvent>(), new Dictionary<int, string>());
        named = ExtrasBlob.Unpack(ExtrasBlob.Pack(named));
        string Said(IEnumerable<EffectRow> rows) => string.Join("; ", rows.Select(r => $"{Aion2SkillNames.EffectNameOf(r.SkillId, r.Part, "de")}/{r.Skill.Length > 0}/{r.Uptime:0}"));
        string said = $"{Said(FightEffects.OnBoss(named, Boss, players, T0, At(100)))} | {Said(FightEffects.Buffs(named, You, players, T0, At(100)))} | {Said(FightEffects.Buffs(named, Healer, players, T0, At(100)))}";
        bool upload = FightEffects.FromOthersOn(named, Boss, T0, At(100), Aion2SkillNames.NameOf) is [{ Skill: "" } bolt] && bolt.Name == Aion2SkillNames.NameOf(14050000);
        bool ownNames = said == "Blutung/True/10 | LP-Regeneration/True/20; /False/10 | /False/20" && upload;
        Console.WriteLine($"  -> an effect goes by the game's name for it with its skill beside it, the upload by the skill: {ownNames}{(ownNames ? "" : $" ({said})")}");
        return helpful && harmful && onBoss && ownNames;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.05;

    /// <summary>A stay with one boss fight of 100 s: you hit most, the healer heals and dies once, the third hits hardest once; the boss is out of sight from 40 to 70 s.</summary>
    private static (SessionInfo Stay, FightExtras Extras) Sample()
    {
        var recorder = new SessionRecorder(_ => SessionKind.Instance)
        {
            Identify = id => id switch { You => ("Aahz", "Sorcerer"), Healer => ("Skeeve", "Cleric"), Third => ("Tanda", "Ranger"), Boss => ("Decaying Durvati", null), Add => ("Dratona", null), _ => (null, null) },
            IdentifyBoss = id => id == Boss ? (2300155, 78) : null,
            IdentifyPlayer = id => id <= Third ? new PlayerMeta(1000 + id, 2002, 400_000 + id) : null,
            SeenProfileSource = id => new Aion2SeenProfile(null, null, Array.Empty<Aion2EquippedItem>(), 78, 5000 + id, 400_000 + id, new[] { new Aion2WornItem(1, 100001, 20) }),
            OwnIdSource = () => You,
            HpSource = (id, _, _) => id == Boss ? new TargetHp(1_000_000, new[] { new HpSample(At(0), 1_000_000), new HpSample(At(40), 700_000), new HpSample(At(70), 500_000), new HpSample(At(100), 0) }, Array.Empty<DateTime>()) : null,
        };
        recorder.Enter(new ZoneChange(At(-60), Nest));
        var events = new List<DamageEvent>();
        for (int s = 0; s <= 100; s++)
        {
            if (s is <= 40 or >= 70)
            {
                events.Add(new DamageEvent(At(s), You, Boss, 7_000, false, "a", s % 2 == 0, SkillId: 15040000, Kinds: HitKinds.Back));
                events.Add(new DamageEvent(At(s), Healer, Boss, 2_000, false, "b", SkillId: 17040000, Kinds: HitKinds.Front));
                events.Add(new DamageEvent(At(s), Healer, You, 500, true, "c", SkillId: 17050000));
            }
        }

        events.Add(new DamageEvent(At(100), Third, Boss, 40_000, false, "d", SkillId: 14040000, Kinds: HitKinds.Perfect));
        events.Add(new DamageEvent(At(79), Boss, Healer, 9_000, false, "Attack", SkillId: 1605306));
        events.Add(new DamageEvent(At(120), You, Add, 1_000, false, "a", SkillId: 15040000));
        recorder.Feed(new CombatBatch(events.OrderBy(e => e.Timestamp).ToList(), Array.Empty<AvoidEvent>(), new[] { new KillEvent(At(80.05), Boss, Healer, true, 1605306) },
            Enrages: new[] { new EnrageMark(At(90), Boss, At(0)) }));
        recorder.Enter(new ZoneChange(At(300), 1010));
        var extras = new FightExtras(new[] { new SkillUse(At(1), You, 15040000) }, Array.Empty<BuffEvent>(), new[] { new StaggerEvent(At(30), Boss, 0, 0, true), new StaggerEvent(At(35), Add, 0, 0, true) },
            new Dictionary<int, string>(), Deaths: new[] { new DeathRecord(At(80), Healer, At(95)) }, Cooldowns: new[] { new CooldownMark(At(1), You, 15040000, false) });
        return (recorder.Sessions[0], extras);
    }

    private static bool Fight()
    {
        (SessionInfo stay, FightExtras extras) = Sample();
        BossAttempt? attempt = SessionAnalyzer.Analyze(stay).Attempts.SingleOrDefault();
        if (attempt is null)
        {
            Console.WriteLine("  -> the sample stay has one boss fight: False");
            return false;
        }

        var fight = new FightModel(stay, attempt, extras, extras.Deaths, stay.OwnId);
        FightPlayer? you = fight.You, healer = fight.Find("skeeve"), third = fight.Find(Third);
        bool who = you is { Rank: 1, IsYou: true, Damage: 72 * 7_000 } && fight.Order[0] == you && healer is { Rank: 2, Healing: 72 * 500 } && third is { Rank: 3 }
            && Near(fight.Share(you, FightMode.Damage), 100.0 * 504_000 / 688_000) && fight.Ranked(FightMode.Heal)[0] == healer && Near(you.PerSecond(FightMode.Damage), 5_040);
        bool death = healer is { Deaths: [{ KillerId: Boss, SkillId: 1605306, Amount: 9_000 }], DeadSeconds: 15 } && fight.Deaths.Count == 1;
        bool medals = you?.Medal == new FightMedal(FightFeat.Damage, 1) && healer?.Medal == new FightMedal(FightFeat.Healing, 1) && third?.Medal == new FightMedal(FightFeat.StrongestHit, 1);
        bool rates = you is { Rates: { Hits: 72, Back: 100, Front: 0 } r } && Near(r.Crit, 100.0 * 37 / 72);
        bool life = fight.LifeAt(20) is { } l && Near(l, 85) && fight.LifeAt(100) is 0 && fight.Gaps is [(40, 70)] && fight.Staggers is [30];
        bool check = FightModel.CheckOf(attempt).Kind == FightCheckKind.Counted || FightModel.CheckOf(attempt).Kind == FightCheckKind.None;
        var run = new FightModel(stay, null, extras, extras.Deaths, stay.OwnId);
        bool whole = run.IsRun && run.You is { Damage: 72 * 7_000 + 1_000 } && run.Fights.Count == 1 && run.Life.Count == 0 && Near(run.Seconds, 120);
        Console.WriteLine($"  -> who did what: rank, share, iDPS, healing, yourself first: {who}");
        Console.WriteLine($"  -> a death with its killer, skill and the time dead: {death}");
        Console.WriteLine($"  -> every player gets the first feat nobody before them has: {medals}");
        Console.WriteLine($"  -> crits and back hits in percent, the boss's life between two readings, out of sight from 40 to 70 s, his stagger only: {rates && life && check}");
        Console.WriteLine($"  -> the whole run holds all hits on monsters: {whole}");
        bool outland = PlayersAgainstPlayers(190) is { You: { Damage: 3_000, Hits.Count: 3, Blows.Count: 1 } } && PlayersAgainstPlayers(62) is { You: { Damage: 3_000 } } arena && arena.Find(Third) is { Taken: 3_000 } && PlayersAgainstPlayers(1010).You is not { Damage: > 0 }
            && Aion2Zones.NameOf(190, "de") == "Abyss-Outland";
        Console.WriteLine($"  -> in the Abyss Outland and in an arena the hits on players are the fight, without the zone's own damage; on a map they are not: {outland}");
        return who && death && medals && rates && life && check && whole && outland;
    }

    /// <summary>Two players of a map hit each other, and the Outland's own blow (skill 5002001) is written on one of them.</summary>
    private static FightModel PlayersAgainstPlayers(int zone)
    {
        var recorder = new SessionRecorder(_ => SessionKind.Map) { Identify = id => id switch { You => ("Aahz", "Gladiator"), Third => ("Tanda", "Ranger"), _ => (null, null) }, OwnIdSource = () => You };
        recorder.Enter(new ZoneChange(At(0), zone));
        var events = Enumerable.Range(1, 3).Select(s => new DamageEvent(At(s), You, Third, 1_000, false, "a", SkillId: 11020000)).ToList();
        events.Add(new DamageEvent(At(4), Third, You, 700, false, "b", SkillId: 14040000));
        events.Add(new DamageEvent(At(5), You, Third, 2_000_000, false, "z", SkillId: 5002001));
        events.Add(new DamageEvent(At(6), Add, You, 9_999_999, false, "z", SkillId: 5009009));
        recorder.Feed(new CombatBatch(events, Array.Empty<AvoidEvent>(), Array.Empty<KillEvent>()));
        recorder.Enter(new ZoneChange(At(300), 1010 + (zone == 1010 ? 100 : 0)));
        return new FightModel(recorder.Sessions[0], null, null, null, You);
    }

    /// <summary>Instances of one name are told apart by the game's word for how hard they are.</summary>
    private static bool Difficulty()
    {
        string De(int zone) => Aion2Zones.DifficultyOf(zone, "de");
        bool words = De(600022) == "Eroberung" && De(600023) == "Eroberung [Schwer]" && De(610012) == "Transzendenz 2" && De(610062) == "Transzendenz 4" && De(1010) == "" && De(0) == "";
        string[] languages = ["de", "en", "fr", "es", "ru", "zh", "zh-TW", "pt", "ja", "ko"];
        bool all = languages.All(l => Aion2Zones.DifficultyOf(600022, l) is { Length: > 0 } normal && Aion2Zones.DifficultyOf(600023, l) is { Length: > 0 } hard && normal != hard);
        Console.WriteLine($"  -> the two Fire Temples and the steps of the transcendence have their word, a map has none: {words}");
        Console.WriteLine($"  -> the words are there in all ten languages: {all}");
        return words && all;
    }

    private static bool Records()
    {
        StayRecord Stay(int day, double minutes, params (string Boss, double Seconds, long Counted, bool Killed)[] fights) =>
            new(T0.AddDays(day), T0.AddDays(day).AddMinutes(minutes), Nest, SessionKind.Instance, 1000,
                fights.Select((f, i) => new AttemptRecord(f.Boss, T0.AddDays(day).AddMinutes(i * 4), T0.AddDays(day).AddMinutes(i * 4).AddSeconds(f.Seconds), f.Counted, f.Killed)).ToList());

        const string nasium = "Manager Nasium", durvati = "Decaying Durvati";
        var records = new FightRecords(new[]
        {
            Stay(0, 12, (nasium, 150, 1_000_000, true), (durvati, 180, 2_000_000, true)),
            Stay(1, 9, (nasium, 120, 1_010_000, true), (durvati, 100, 900_000, true)), // half of the second fight was out of sight: no record
            Stay(2, 6, (nasium, 60, 990_000, false), (durvati, 170, 2_000_000, true)), // the first one not beaten: neither its time nor the run counts
            Stay(3, 5, (nasium, 90, 400_000, true)), // a weaker one of the same name
        });
        bool boss = records.OfBoss(Nest, nasium, 1_000_000) is { Time.TotalSeconds: 120 } best && best.RunStart == T0.AddDays(1) && records.OfBoss(Nest, durvati, 2_000_000) is { Time.TotalSeconds: 170 }
            && records.OfBoss(Nest, nasium, 400_000) is { Time.TotalSeconds: 90 } && records.OfBoss(Nest, nasium, 0) is null && records.CountOf(Nest, nasium, 1_000_000) == 2;
        bool run = records.OfRun(Nest) is { Time.TotalMinutes: 9 } && records.OfRun(1010) is null && records.BossesOf(Nest).SequenceEqual(new[] { nasium, durvati });
        Console.WriteLine($"  -> best times: only won fights that were seen whole, against a boss of the same strength: {boss}");
        Console.WriteLine($"  -> the fastest run with every boss, the bosses in their usual order: {run}");
        return boss && run;
    }

    private static bool File()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aiondps-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            (SessionInfo stay, FightExtras extras) = Sample();
            string path = System.IO.Path.Combine(dir, "fight" + SessionFile.Extension);
            SessionFile.SaveStay(path, stay, extras);
            SessionInfo back = new SessionRecorder(_ => SessionKind.Map).Import(SessionFile.Load(path));
            BossAttempt? before = SessionAnalyzer.Analyze(stay).Attempts.SingleOrDefault(), after = SessionAnalyzer.Analyze(back).Attempts.SingleOrDefault();
            bool fight = before is not null && after is { Killed: true, Enrage.Exact: true } && after.Killed == before.Killed && after.Check == before.Check && after.Enrage == before.Enrage && after.Counted == before.Counted;
            bool people = back.OwnId == You && back.Bosses.GetValueOrDefault(Boss) == (2300155, 78) && back.Players.GetValueOrDefault(Healer) == stay.Players[Healer]
                && back.SeenProfiles.GetValueOrDefault(Third) is { Level: 78, ItemLevel: 5003, Worn: [{ ItemId: 100001, EnchantTotal: 20 }] };
            Console.WriteLine($"  -> a fight from a file is the same fight: won, checked against the boss's hit points, with his rage: {fight}");
            Console.WriteLine($"  -> the file knows the own character, the bosses and what the players wore: {people}");
            return fight && people;
        }
        finally
        {
            try
            {
                System.IO.Directory.Delete(dir, true);
            }
            catch (System.IO.IOException)
            {
                // left in the temporary folder
            }
        }
    }
}
