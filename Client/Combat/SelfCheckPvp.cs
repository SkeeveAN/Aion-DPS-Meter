using AionDPS.Aion2;
using AionDPS.Ui;

namespace AionDPS.Combat;

/// <summary>The PvP alerts of the Abyss (Ui/PvpWatch.cs): an enemy is a player of the other faction, the first one in view sounds once, an enemy marking the player sounds (10 s per player),
/// party members and everything out of the Abyss stay silent. Built from what the lower Abyss recording of 2026-11-18 showed (the faction byte of the first-sight frame, the target frame).</summary>
public static class SelfCheckPvp
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] PvP alerts (Abyss, other faction = enemy):");
        var entities = new Aion2EntityDirectory();
        entities.SetLocalCharacter(new Aion2CharacterInfo(900, "Me", 21, 45, Array.Empty<Aion2EquippedItem>(), DateTime.UtcNow, ServerId: 1304));
        entities.Register(1001, "Friend");
        entities.NoteFaction(1001, 1);
        entities.Register(1002, "Enemy");
        entities.NoteFaction(1002, 2);
        var watch = new PvpWatch();
        DateTime t = new(2026, 11, 18, 20, 40, 0, DateTimeKind.Utc);
        bool ok = true;

        // out of the Abyss nothing sounds, even with an enemy in view
        entities.NoteAppearance(1002);
        bool quiet = watch.Poll(entities, 1010, t, true, true).Count == 0 && !watch.Active;
        Console.WriteLine($"  -> no alert outside the Abyss: {quiet}");
        ok &= quiet;

        // just came into the Abyss: what is in view is no news; once nobody has been in view for a second the watch is armed
        entities.NotePlayerGone(1002);
        watch.Poll(entities, 20, t, true, true);
        watch.Poll(entities, 20, t.AddSeconds(2), true, true);
        entities.NoteAppearance(1001); // a friend: no sound
        bool friend = watch.Poll(entities, 20, t.AddSeconds(3), true, true).Count == 0;
        entities.NoteAppearance(1002);
        var near = watch.Poll(entities, 20, t.AddSeconds(4), true, true);
        bool enemyNear = near.Count == 1 && near[0].Kind == PvpAlertKind.EnemyNear && near[0].Name == "Enemy";
        bool once = watch.Poll(entities, 20, t.AddSeconds(5), true, true).Count == 0; // he stays in view: no second sound
        Console.WriteLine($"  -> a friend makes no sound ({friend}), the first enemy one ({enemyNear}), the same enemy staying in view none ({once})");
        ok &= friend && enemyNear && once;

        // the enemy marks the local player: one sound, not again within 10 s; a friend marking him is none
        entities.NoteActorTarget(1001, 900, t.AddSeconds(6));
        entities.NoteActorTarget(1002, 900, t.AddSeconds(6));
        var marked = watch.Poll(entities, 20, t.AddSeconds(6), true, true);
        entities.NoteActorTarget(1002, 900, t.AddSeconds(9));
        bool again = watch.Poll(entities, 20, t.AddSeconds(9), true, true).Count == 0;
        entities.NoteActorTarget(1002, 900, t.AddSeconds(17));
        bool later = watch.Poll(entities, 20, t.AddSeconds(17), true, true).Count == 1;
        bool targeted = marked.Count == 1 && marked[0].Kind == PvpAlertKind.TargetedByEnemy && marked[0].Name == "Enemy";
        Console.WriteLine($"  -> the enemy marking the player: one sound ({targeted}), none within 10 s ({again}), one after ({later})");
        ok &= targeted && again && later;

        // the options switch each sound off
        entities.NoteActorTarget(1002, 900, t.AddSeconds(40));
        bool off = watch.Poll(entities, 20, t.AddSeconds(40), false, false).Count == 0;
        Console.WriteLine($"  -> both options off: no sound: {off}");
        ok &= off;

        // the player is gone, the zone changes: nobody is in view any more
        entities.NotePlayerGone(1002);
        entities.NoteAppearance(1002);
        entities.NoteZone(20);
        entities.NoteZone(23);
        bool cleared = entities.HostilePlayersInView().Count == 0;
        Console.WriteLine($"  -> a change of zone clears the view: {cleared}");
        ok &= cleared;

        // the Abyss Outland (zone 190): everyone is an enemy, the own faction and even a party member too; only the local player himself is not
        var arena = new PvpWatch();
        entities.NoteParty(new[] { "Friend" }, t);
        entities.NoteZone(190);
        arena.Poll(entities, 190, t, true, true);
        entities.NoteAppearance(900);
        arena.Poll(entities, 190, t.AddSeconds(1), true, true);
        bool self = arena.Poll(entities, 190, t.AddSeconds(3), true, true).Count == 0;
        entities.NoteAppearance(1001);
        var all = arena.Poll(entities, 190, t.AddSeconds(4), true, true);
        entities.NoteActorTarget(1001, 900, t.AddSeconds(5));
        entities.NoteActorTarget(5555, 900, t.AddSeconds(5)); // not a player in view: a monster
        var aimed = arena.Poll(entities, 190, t.AddSeconds(5), true, true);
        bool everyone = all.Count == 1 && all[0] is { Kind: PvpAlertKind.EnemyNear, Name: "Player #1" } && aimed.Count == 1 && aimed[0] is { Kind: PvpAlertKind.TargetedByEnemy, Name: "Player #1" }; // nameless there, as in the game
        entities.NoteZone(20);
        var back = new PvpWatch();
        back.Poll(entities, 20, t, true, true);
        back.Poll(entities, 20, t.AddSeconds(2), true, true);
        entities.NoteAppearance(1001);
        bool friendAgain = back.Poll(entities, 20, t.AddSeconds(3), true, true).Count == 0;
        Console.WriteLine($"  -> Abyss Outland: the own faction is an enemy ({everyone}), the player himself is not ({self}); back in the Abyss a friend is a friend ({friendAgain})");
        ok &= everyone && self && friendAgain;

        // killed by a player: the game's death notice names him a moment after the hit points hit 0; the overlay first knows nothing, then him, with or without his counted hit
        KilledByData? Killed(int victim, bool counted, bool monster)
        {
            var there = new Aion2EntityDirectory();
            there.LocalPlayerId = victim;
            there.Register(victim, "Aahz");
            there.Register(1700, "Kuro");
            there.NoteClass(1700, "Assassin");
            there.HitPoints.Note(victim, t, 900);
            there.HitPoints.Note(victim, t.AddSeconds(5), 0);
            var hits = new List<DamageEvent> { new(t.AddSeconds(4), 1700, victim, 70, false, "x", SkillId: 13030250) };
            if (counted)
            {
                hits.Add(new DamageEvent(t.AddSeconds(4.9), 1700, victim, 842, false, "y", SkillId: 13010250));
            }

            bool early = KilledByView.Build(there, hits, t.AddSeconds(5.01)) is { Killer: "Kuro" };
            if (!monster)
            {
                there.HitPoints.NoteKillCredit(victim, 13010250, t.AddSeconds(5.05), 1700);
            }

            return early ? null : KilledByView.Build(there, hits, t.AddSeconds(6));
        }

        bool killer = Killed(901, true, false) is { Killer: "Kuro", Damage: 842, Skill.Length: > 0 } && Killed(902, false, false) is { Killer: "Kuro", Damage: 0, Skill.Length: > 0 }
            && Killed(903, true, true) is { Killer: var nobody } && nobody != "Kuro";
        KilledByView.Build(new Aion2EntityDirectory(), Array.Empty<DamageEvent>(), t); // forget it again

        // killed by an ordinary monster of the map: it is known by its npc id only; of two blows in one moment the last one counts
        var wild = new Aion2EntityDirectory();
        wild.LocalPlayerId = 904;
        wild.RegisterNpc(20909, 2600449);
        wild.HitPoints.Note(904, t, 900);
        wild.HitPoints.Note(904, t.AddSeconds(5), 0);
        var bites = new[] { 100, 442 }.Select(n => new DamageEvent(t.AddSeconds(4.9), 20909, 904, n, false, "Attack", SkillId: 1226200)).ToList();
        killer &= wild.NameFor(20909) is null && KilledByView.Build(wild, bites, t.AddSeconds(5.1)) is { Damage: 442 } bitten && bitten.Killer == wild.MonsterNameFor(20909);
        KilledByView.Build(new Aion2EntityDirectory(), Array.Empty<DamageEvent>(), t);
        Console.WriteLine($"  -> killed by: the overlay names a player as soon as the game does, and every monster: {killer}");
        ok &= killer;

        // killed by a nameless helper of a boss (Broodkeeper Nayatman, 2026-12-30): the boss whose attacks are of the same family is named; without one, or with two, nobody is
        string? Helper(int victim, params (int Entity, int Npc, int Skill)[] others)
        {
            var room = new Aion2EntityDirectory();
            room.LocalPlayerId = victim;
            room.RegisterNpc(58310, 2920407);
            room.HitPoints.Note(victim, t, 900);
            room.HitPoints.Note(victim, t.AddSeconds(5), 0);
            var blows = new List<DamageEvent>();
            foreach ((int entity, int npc, int skill) in others)
            {
                room.RegisterNpc(entity, npc);
                blows.Add(new DamageEvent(t.AddSeconds(1), entity, victim, 3047, false, "Attack", SkillId: skill));
            }

            blows.Add(new DamageEvent(t.AddSeconds(4.9), 58310, victim, 22240, false, "Attack", SkillId: 1605345));
            KilledByData? data = KilledByView.Build(room, blows, t.AddSeconds(5.1));
            KilledByView.Build(new Aion2EntityDirectory(), Array.Empty<DamageEvent>(), t);
            return data is { Damage: 22240 } ? data.Killer : null;
        }

        string unknown = LocalizationManager.Instance["Sessions.Boss.Unknown"];
        string? nayatman = Helper(905, (700, 2300154, 1605304), (701, 2300155, 1607175));
        bool helper = nayatman == ShownNames.Of("Broodkeeper Nayatman") && Helper(906, (701, 2300155, 1607175)) == unknown
            && Helper(907, (700, 2300154, 1605304), (701, 2300155, 1605310)) == unknown;
        Console.WriteLine($"  -> killed by a nameless helper: the boss with the same attacks is named, else nobody: {helper} ({nayatman})");
        ok &= helper;

        // the damage taken lists name the helper's blows the same way, an attack of no known family stays a monster's
        DamageEvent Blow(int from, int skill) => new(t, from, 905, 100, false, "Attack", SkillId: skill);
        var taken = new[] { Blow(700, 1605304), Blow(58310, 1605345), Blow(58310, 1605346), Blow(58311, 1607175) };
        Func<DamageEvent, string?> attacker = Deaths.AttackerNames(taken, id => id == 700 ? "Broodkeeper Nayatman" : null);
        bool list = string.Join("|", taken.Select(b => attacker(b) ?? "-")) == "Broodkeeper Nayatman|Broodkeeper Nayatman|Broodkeeper Nayatman|-";
        Console.WriteLine($"  -> damage taken: the blows of the nameless helper stand with the boss's: {list}");
        ok &= list;
        return ok;
    }
}
