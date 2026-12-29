using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Data;
using AionDPS.Ui;

namespace AionDPS.Combat;

/// <summary>The profile: where the levels of the skills come from, which places for stones are open, and what a worn piece adds to an attribute.</summary>
public static class SelfCheckProfile
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Profile (levels, stones, sources):");
        const int cut = 11010000, sharp = 11020000, burst = 11030000, wrath = 11040000, rush = 11280000;

        // the level is learned + Daevanion + arcana + gear; what the known sources do not explain is "other", and when they say more than the level has (a preset from before a change of gear) only learned and the rest are told apart
        Dictionary<int, int> boards = new() { [cut] = 4 }, arcana = new() { [cut] = 5 }, gear = new() { [cut] = 1 };
        SkillParts Of(int level, int learned) => CharacterProfile.PartsOf(new Aion2SkillEntry(cut, level, learned), boards, arcana, gear);
        bool exact = Of(20, 10) == new SkillParts(10, 4, 5, 1, 0);
        bool more = Of(22, 10) == new SkillParts(10, 4, 5, 1, 2);
        bool less = Of(16, 10) == new SkillParts(10, 0, 0, 0, 6);
        bool plain = CharacterProfile.PartsOf(new Aion2SkillEntry(sharp, 9, 9), boards, arcana, gear) == new SkillParts(9, 0, 0, 0, 0);
        bool levels = exact && more && less && plain;
        Console.WriteLine($"  -> a level is told apart by its sources: {exact}, a rest is named: {more}, sources that do not fit are not guessed: {less}, a skill without a bonus: {plain}");

        // a follow-up of a chain has the level of the chain's first skill (Sharp Strike > Burst Strike > Wrath Strike), not one of its own
        var chain = new[] { new Aion2SkillEntry(wrath, 16, 16), new Aion2SkillEntry(burst, 16, 16), new Aion2SkillEntry(sharp, 16, 10), new Aion2SkillEntry(rush, 16, 10) };
        bool first = CharacterProfile.FirstOfChain(chain[0], chain) == chain[2] && CharacterProfile.FirstOfChain(chain[1], chain) == chain[2];
        bool own = CharacterProfile.FirstOfChain(chain[2], chain) == chain[2] && CharacterProfile.FirstOfChain(chain[3], chain) == chain[3];
        Aion2SkillEntry odd = chain[1] with { Level = 12 };
        bool other = CharacterProfile.FirstOfChain(odd, new[] { odd, chain[2] }) == odd;
        Console.WriteLine($"  -> a follow-up takes the level of its first skill: {first}, every other skill has its own: {own}, one with another level too: {other}");

        // the places for stones open at skill level 8, 12 and 20; a place that was open once stays open (a stone in it shows that)
        (int, int, int) Stones(params Aion2SkillEntry[] skills) => CharacterProfile.Stones(skills);
        bool shut = Stones(new Aion2SkillEntry(rush, 16, 10, Stones: new[] { 4, 5, 0 })) == (2, 0, 1) && Stones(new Aion2SkillEntry(rush, 5, 4, Stones: new[] { 0, 0, 0 })) == (0, 0, 3);
        bool free = Stones(new Aion2SkillEntry(rush, 20, 10, Stones: new[] { 4, 5, 0 })) == (2, 1, 0) && Stones(new Aion2SkillEntry(rush, 13, 10, Stones: new[] { 1, 0, 0 })) == (1, 1, 1);
        bool stays = Stones(new Aion2SkillEntry(rush, 9, 9, Stones: new[] { 3, 2, 5 })) == (3, 0, 0) && Stones(new Aion2SkillEntry(rush, 7, 7, Stones: new[] { 0, 2, 0 })) == (1, 1, 1);
        bool only = Stones(new Aion2SkillEntry(rush, 20, 20, Stigma: true, Stones: new[] { 1, 2, 3, 4, 0 }), new Aion2SkillEntry(burst, 16, 16)) == (0, 0, 0);
        bool places = shut && free && stays && only;
        Console.WriteLine($"  -> stones: a place that is still shut: {shut}, a free one: {free}, one that was open stays open: {stays}, only active skills count: {only}");

        // what a piece adds to Might (1) or to Zikel's Destruction (13): its rolled lines and the Lord values of an arcanum
        var ring = new Aion2EquippedItem(13, 1, Stats: new[] { new Aion2RolledStat(1, 11), new Aion2RolledStat(128, 30), new Aion2RolledStat(1, 4) });
        var card = new Aion2EquippedItem(41, 2, Arcana: new Aion2ArcanaDetails(0, 13, 20, Array.Empty<Aion2SkillBonus>(), new[] { new Aion2GodStat(1, 6) }));
        bool gives = CharacterProfile.Gives(ring, 1) == 15 && CharacterProfile.Gives(ring, 13) == 0 && CharacterProfile.Gives(card, 13) == 20 && CharacterProfile.Gives(card, 1) == 6;
        bool most = Aion2ArcanaCatalog.MaxLevel(1) == 2 && Aion2ArcanaCatalog.MaxLevel(4) == 5 && Aion2ArcanaCatalog.MaxLevel(9) is null;
        Console.WriteLine($"  -> what a piece adds to a value: {gives}, the last level of an arcanum by its grade: {most}");

        // the game's list does not flag a stigma that the preset does not use; its five places give it away and are no places to fill
        var quiet = new Aion2SkillEntry(15400000, 3, 3, Stones: new[] { 1, 2, 3, 4, 0 });
        bool stigma = CharacterProfile.IsStigma(quiet) && !CharacterProfile.IsStigma(quiet with { Stones = new[] { 1, 2, 3 } }) && CharacterProfile.Stones(new[] { quiet }) == (0, 0, 0);

        // a node gives "150": 1.5 % combat speed, but 100 HP
        GearCalcData? data = GearCalcData.Load();
        List<string> tokens = Enumerable.Range(1, 99).SelectMany(Aion2DaevanionCatalog.NodesOfBoard).Where(n => n.Type == "Stat").Select(n => n.Key).Distinct().ToList();
        bool percent = tokens.Count > 30 && data is not null && tokens.All(t => data.Stats.GetValueOrDefault(t) is not { } def || def.Percent == CharacterProfile.IsPercent(t))
            && CharacterProfile.IsPercent("PvPDecreaseDamage") && CharacterProfile.IsPercent("MaxHPRatio") && !CharacterProfile.IsPercent("BossNpcDefense");
        Console.WriteLine($"  -> a stigma without its flag: {stigma}, the percentages of the boards: {percent}");

        // what a piece carries has its name and value as the game shows them, also a stat the gear calculator does not know but the species table does (52), and a god stone
        IReadOnlyList<GearLine>? lines = data is null ? null : GearScoring.Rate(data, "", "", 0, new[] { new Aion2RolledStat(282, 1298), new Aion2RolledStat(317, 51), new Aion2RolledStat(448, 250), new Aion2RolledStat(52, 40) }, null, "de")?.Lines;
        bool named = lines is { Count: 4 } && lines[0] is { Label: "Kampftempo" } && lines[0].Value == 12.98.ToString("0.##") + " %" && lines[1].Value == "51" && lines[2].Value == 2.5.ToString("0.##") + " %" && lines[3].Value == "40"
            && lines.All(l => l.Label.Length > 0 && !l.Label.StartsWith("Stat ", StringComparison.Ordinal));
        bool god = Aion2ItemNames.NameOf(19950011, "de") == "Götterstein: Zikels Splitter" && Aion2ItemNames.NameOf(19950012, "en") == "Theostone: Tassin's Command";
        bool symbols = Enumerable.Range(2, 5).All(species => CharacterPage.SpeciesGlyph(species) is not null);
        Console.WriteLine($"  -> the lines of a piece have names: {named}, the god stone has one: {god}, every species has its symbol: {symbols}");

        // nothing to swap means finished only when every piece is a gold one whose lines can go on and none lacks its soul binding: the gear of a level 45 character stood at 14 % and "done"
        string? Before(int item, params Aion2RolledStat[] rolled) => data is null ? "" : GearCalcPage.SheetFor(data, "Aahz", 6, "Gladiator", 45, new[] { new Aion2EquippedItem(7, item, Stats: rolled) }, null, Array.Empty<Aion2SkillEntry>())?.Before;
        int low = data?.Items.First(i => i.Value is { Slot: "gloves", Lines: > 0 } && data.DeadEnd(i.Key)).Key ?? 0, high = data?.Items.First(i => i.Value is { Slot: "gloves", Lines: > 0 } && data.Carries(i.Key)).Key ?? 0;
        var rolls = new[] { new Aion2RolledStat(193, 100), new Aion2RolledStat(199, 50) };
        bool under = Before(low, rolls) == "GearCalc.Plan.Low", unbound = Before(high) == "Profile.Unbound", good = Before(high, rolls) is null;
        Console.WriteLine($"  -> gear with nothing to swap is not finished with a blue piece: {under}, nor without a soul binding: {unbound}, else it is: {good}");

        // the server says its times in UTC, the page in the player's time
        bool clock = CharacterPage.ServerTime("2026-12-20 05:31:42") == new DateTime(2026, 12, 20, 5, 31, 42, DateTimeKind.Utc).ToLocalTime().ToString("g") && CharacterPage.ServerTime("yesterday") == "yesterday";
        Console.WriteLine($"  -> the server's time is shown in the player's time: {clock}");

        // names whose key is put together while the page is drawn: the weapon of every class, the slots, the attributes and Lords, the boards, the grades
        List<string> words = ClassCatalog.Classes.SelectMany(c => CharacterPage.SlotKinds.Values.Select(kind => CharacterPage.SlotName(kind, c)))
            .Concat(Aion2AttributeTable.Nodes.Select(n => "Character.Attr." + n.Key)
                .Concat(Aion2AttributeTable.Nodes.Where(n => n.Lord).Select(n => "Character.Lord." + n.Key))
                .Concat(Enumerable.Range(1, 8).Select(i => "Profile.Board." + i))
                .Concat(Enumerable.Range(1, 7).Select(i => "Profile.Grade." + i)).Select(key => LocalizationManager.Instance[key]))
            .Where(word => word.StartsWith("Profile.", StringComparison.Ordinal) || word.StartsWith("Character.", StringComparison.Ordinal) || word.StartsWith("Details.", StringComparison.Ordinal)).Distinct().ToList();
        Console.WriteLine($"  -> no name is missing: {words.Count == 0} {string.Join(", ", words)}");
        return levels && first && own && other && places && gives && most && stigma && percent && named && god && symbols && under && unbound && good && clock && words.Count == 0;
    }
}
