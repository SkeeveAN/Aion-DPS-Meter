using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Combat;

/// <summary>The gear calculator: the data file reads, the chances add up to 100 %, the notes of the pieces follow the rules (crafted 102 = S+, Ludra 102 and a drop of 86 = S), a rated piece of the user's screenshots
/// comes out as it should and the plan of a real character has the numbers of the draft that was approved.</summary>
public static class SelfCheckGearCalc
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Gear calculator (data, chances, notes):");
        GearCalcData? data = GearCalcData.Load();
        if (data is null)
        {
            Console.WriteLine("  -> the data file gear_calc.json is missing: False");
            return false;
        }

        bool ok = data.Items.Count > 500 && data.Stats.Count > 40 && data.Classes.ContainsKey("gladiator") && data.Slots.Count >= 12;
        bool chances = data.Items.Values.Where(i => i.Pool.Length > 0).All(i => i.TotalWeight == 100000);
        bool bestGloves = data.Best.TryGetValue("light", out var light) && light.TryGetValue("gladiator", out var gladiator) && gladiator.GetValueOrDefault("gloves") == 210520006;
        bool chain = data.Chains.TryGetValue("light", out var chains) && chains.TryGetValue("gloves", out var steps) && steps.Count >= 8 && steps[^1].Ids.Contains(210520006) && steps[0].Level == 62;
        string[] unnamed = data.Items.Values.SelectMany(i => i.Pool).Select(p => p.Token).Distinct().Where(t => !data.Ids.ContainsValue(t)).ToArray();
        bool named = unnamed.Length == 0;
        Console.WriteLine($"  -> every stat that can be rolled has its number in the stream: {named}{(named ? "" : " (" + string.Join(", ", unnamed) + ")")}");
        Console.WriteLine($"  -> data: {data.Items.Count} items, {data.Stats.Count} stats, chances add up to 100 % in every pool: {chances}, best gloves of a light Gladiator: {bestGloves}, craft chain of eight steps: {chain}");

        // the reader of the game's messages leaves out a worn piece the item list does not have: the Ancient Spirit Guard of the patch of 16 December was "not read yet" (2026-12-24)
        string[] unlisted = data.Items.Where(i => Aion2.Protocol.Aion2ItemCatalog.Find(i.Key) is not { } listed || listed.ItemLevel != i.Value.Level).Select(i => i.Key.ToString()).ToArray();
        string[] noPicture = data.Items.Keys.Where(id => Aion2.Protocol.Aion2Artwork.ItemIconPath(id) is null).Select(id => id.ToString()).ToArray();
        bool listedAll = unlisted.Length == 0 && noPicture.Length == 0;
        Console.WriteLine($"  -> every piece is in the item list with its level and has its picture: {listedAll}{(listedAll ? "" : $" (not listed: {string.Join(", ", unlisted.Take(8))} ... {unlisted.Length}; no picture: {string.Join(", ", noPicture.Take(8))} ... {noPicture.Length})")}");

        bool tiers = GearScoring.ItemTier("craft", 102) == "S+" && GearScoring.ItemTier("ludra", 102) == "S" && GearScoring.ItemTier("drop", 86) == "S" && GearScoring.ItemTier("craft", 94) == "S"
            && GearScoring.ItemTier("drop", 70) == "A" && GearScoring.ItemTier("drop", 54) == "B" && GearScoring.ItemTier("drop", 45) == "C" && GearScoring.ItemTier("drop", 30) == "D";
        bool rolls = GearScoring.RollTier(4, 4, 98, true) == "S+" && GearScoring.RollTier(4, 4, 98, false) == "S" && GearScoring.RollTier(4, 4, 70, false) == "A"
            && GearScoring.RollTier(3, 4, 90, false) == "B" && GearScoring.RollTier(2, 4, 90, false) == "C" && GearScoring.RollTier(1, 4, 90, false) == "D" && GearScoring.RollTier(0, 4, 0, false) == "F";
        Console.WriteLine($"  -> notes of the items by origin and level: {tiers}, notes of the rolls: {rolls}");

        // the gloves of the user's screenshot (Nuakums, level 86 drop): critical 29, precision 37, perfection 3.2 %, combat speed 6.9 %; the wisdom stone not used
        int Id(string token) => data.Stats[token].Id!.Value;
        var stats = new[] { new Aion2RolledStat(Id("Critical"), 29), new Aion2RolledStat(Id("WeaponAccuracy"), 37), new Aion2RolledStat(Id("Perfect"), 320), new Aion2RolledStat(Id("CombatSpeed"), 686) };
        GearRating? rating = GearScoring.Rate(data, "gloves", "gladiator", 210530053, stats, null, "en");
        bool rated = rating is not null && rating.ItemTier == "S" && rating.RollTier == "S" && rating.InGuide == 4 && rating.Total == 4 && rating.WisdomFree && !rating.WisdomUsed && rating.AverageQuality > 90;
        Console.WriteLine($"  -> the gloves of the screenshot: item {rating?.ItemTier}, rolls {rating?.RollTier}, {rating?.InGuide}/{rating?.Total} lines in the guide, wisdom stone free: {rated}");

        // a fifth line (the wisdom stone) makes the piece count as used
        var five = stats.Append(new Aion2RolledStat(Id("WeaponFixingDamage"), 20)).ToArray();
        GearRating? used = GearScoring.Rate(data, "gloves", "gladiator", 210530053, five, null, "en");
        bool wisdom = used is { WisdomUsed: true, WisdomFree: false, Total: 5 };
        Console.WriteLine($"  -> a fifth line counts as the wisdom stone used: {wisdom}");

        // a re-roll during the session: the frame of 2026-12-03 00:54:07 (a cape; LP regeneration 32, critical 22, back defence 200, vitality 11) replaces the rolled lines
        // of the piece with that key and the purple extra line stays
        byte[] frame = Convert.FromHexString("3056000026BC0400006900000104C200200000008000160000006300C800000004000B00000000");
        bool read = Aion2.Protocol.Aion2FrameDecoder.TryReadItemStats(frame, out long key, out List<Aion2RolledStat> rerolled)
            && key == 0x000000690000_04BC26L && rerolled.Count == 4 && rerolled[0] is { StatId: 194, Value: 32 } && rerolled[1] is { StatId: 128, Value: 22 } && rerolled[2] is { StatId: 99, Value: 200 } && rerolled[3] is { StatId: 4, Value: 11 };
        var directory = new Aion2EntityDirectory();
        var oldLines = new[] { new Aion2RolledStat(128, 10), new Aion2RolledStat(317, 14), new Aion2RolledStat(99, 182), new Aion2RolledStat(41, 105), new Aion2RolledStat(32, 700) };
        directory.SetLocalEquipment(new[] { new Aion2EquippedItem(19, 210730053, 16, Stats: oldLines, Uid: key, BaseStatCount: 4), new Aion2EquippedItem(7, 210530053, 16, Stats: oldLines, Uid: 12345, BaseStatCount: 4) });
        bool applied = directory.UpdateLocalItemStats(key, rerolled);
        Aion2EquippedItem cape = directory.LocalEquipment.First(i => i.SlotIndex == 19);
        Aion2EquippedItem gloves2 = directory.LocalEquipment.First(i => i.SlotIndex == 7);
        bool replaced = applied && cape.Stats is { Count: 5 } && cape.Stats[0].StatId == 194 && cape.Stats[4] is { StatId: 32, Value: 700 } && gloves2.Stats!.Count == 5 && gloves2.Stats[0].Value == 10
            && !directory.UpdateLocalItemStats(999, rerolled);
        Console.WriteLine($"  -> a re-roll frame is read: {read}; it replaces the rolled lines of that piece only and keeps the extra line: {replaced}");

        // one changed line: the frame of 2026-12-03 01:08:15 (a helmet; critical defence 232 -> vitality 18)
        byte[] lineFrame = Convert.FromHexString("3256000024110D0000330000290000000000010400120000000000000000");
        bool lineRead = Aion2.Protocol.Aion2FrameDecoder.TryReadItemLineChange(lineFrame, out long helmKey, out int replacedStat, out Aion2RolledStat vitality)
            && helmKey == 0x00003300000D1124L && replacedStat == 41 && vitality is { StatId: 4, Value: 18 };
        var helmLines = new[] { new Aion2RolledStat(128, 34), new Aion2RolledStat(425, 208), new Aion2RolledStat(318, 37), new Aion2RolledStat(41, 232) };
        directory.SetLocalEquipment(new[] { new Aion2EquippedItem(3, 210330053, 15, Stats: helmLines, Uid: helmKey, BaseStatCount: 4) });
        bool lineApplied = directory.ReplaceLocalItemStat(helmKey, replacedStat, vitality)
            && directory.LocalEquipment[0].Stats is { Count: 4 } after && after[3] is { StatId: 4, Value: 18 } && after[0].Value == 34 && !directory.ReplaceLocalItemStat(helmKey, 41, vitality);
        Console.WriteLine($"  -> a single changed line is read: {lineRead}; it takes the place of the old line and nothing else changes: {lineApplied}");

        // a piece put on: the frame of 2026-12-13 14:27:06 (a crafted Splendent White Dragon Lord Greatsword goes on slot 1, container 11) replaces the weapon in the list, the rest stays
        byte[] putOn = Convert.FromHexString("1B560101013304050000C00100B173900601000000000000000B0100000000044161687A000000000000000014000000000000000000000000007E000000010400000000000000000000000000000000000000000000000000000000353B030000001805010300000000000000000000000000041A01AA04000001001E0000008000450000009200FD020000041A010000000001000000000080000000000092000000000001109CA8000101109CA80000000000000007");
        var worn = new Aion2EntityDirectory();
        var wornList = Enumerable.Range(2, 9).Select(slot => new Aion2EquippedItem(slot, 210330053 + slot, 16)).Prepend(new Aion2EquippedItem(1, 110130051, 20)).ToList();
        worn.SetLocalEquipment(wornList);
        new Aion2.Protocol.Aion2FrameDecoder(Aion2.Protocol.Aion2Protocol.Load(), worn).Decode(putOn, new DateTime(2026, 12, 13, 13, 27, 6, DateTimeKind.Utc)).ToList();
        bool swapped = worn.LocalEquipment.Count == 10 && worn.LocalEquipment.First(i => i.SlotIndex == 1).ItemId == 110130097 && worn.LocalEquipment.First(i => i.SlotIndex == 2).ItemId == 210330055 && worn.LocalEquipment.First(i => i.SlotIndex == 1).Stats is { Count: > 0 };
        Console.WriteLine($"  -> a piece put on in the game replaces the one of its slot, the other slots stay: {swapped}");

        // a piece of a new set: the frame of 2026-12-24 20:02:21 (the Ancient Spirit Guard +20 goes on slot 2)
        byte[] newGuard = Convert.FromHexString("1B56010101F91E0C00004F0000EB10DB0601000000000000000B0200000000000000000000000000140000000000000000000000000097000000020504BC7A1E66000204BC7A1E4D020204BC7A1E85000304BC7A1E68000304BC7A1E800003353B0300000018050103BC693001000000000000000000051A01E80300000100170000002000F90200009200F9020000050018000000051A01000000000100000000002000000000009200000000000500000000000000000000000007");
        new Aion2.Protocol.Aion2FrameDecoder(Aion2.Protocol.Aion2Protocol.Load(), worn).Decode(newGuard, new DateTime(2026, 12, 24, 19, 2, 21, DateTimeKind.Utc)).ToList();
        Aion2EquippedItem? guard = worn.LocalEquipment.FirstOrDefault(i => i.SlotIndex == 2);
        string guardLines = string.Join(" ", guard?.Stats?.Select(s => s.StatId + ":" + s.Value) ?? Array.Empty<string>());
        bool newSet = guard is { ItemId: 115020011, Enchant: 20 } && guardLines == "282:1000 1:23 32:761 146:761 5:24" && worn.LocalEquipment.Count == 10;
        Console.WriteLine($"  -> a piece of the newest set takes its slot with its five lines: {newSet}");
        // the tooltip of that evening: two blue stones, three golden ones, item level 110 (+41) = 20 plus steps, 3 for the god stone, 3 per blue and 4 per golden stone
        string guardStones = string.Join(" ", guard?.Stones?.Select(s => s.StatId + "/" + s.Tier) ?? Array.Empty<string>());
        bool stones = guardStones == "102/3 589/3 133/4 104/4 128/4" && guard!.Enchant + 3 + guard.Stones!.Sum(s => s.Tier) == 41;
        Console.WriteLine($"  -> its stones have the colours of the tooltip (3 blue, 4 gold): {stones}{(stones ? "" : $" ({guardStones})")}");

        // 2026-12-25 18:35:15, shoulders: Shock Hit +1 became Protection Armor +1, the page stayed as it was because it only looked at the number of skills
        Ui.GearPiece Shoulders(int skill, int stone) => new(4, 210430053, 17, new[] { new Aion2Stone(stone, 2) }, new[] { new Aion2RolledStat(128, 32) }, new[] { new Aion2SkillBonus(skill, 1) });
        string shown = Ui.GearCalcPage.MarkOf(Shoulders(11760000, 128));
        bool redrawn = shown == Ui.GearCalcPage.MarkOf(Shoulders(11760000, 128)) && shown != Ui.GearCalcPage.MarkOf(Shoulders(11720000, 128)) && shown != Ui.GearCalcPage.MarkOf(Shoulders(11760000, 116));
        Console.WriteLine($"  -> the page is drawn again when a skill line becomes another skill or a stone changes: {redrawn}");

        bool live = LiveChanges(data);
        bool plan = Plan(data) && Limits(data);

        ok &= named && live && redrawn && chances && bestGloves && chain && tiers && rolls && rated && wisdom && read && replaced && lineRead && lineApplied && swapped && newSet && stones && listedAll && plan;
        Console.WriteLine($"  -> {(ok ? "OK" : "FAILED")}");
        return ok;
    }

    /// <summary>What the game sends about a worn piece, in frames of the recordings of December 2026: a login entry with a flag byte before the crafter's name, and changes that touch only a skill line.</summary>
    private static bool LiveChanges(GearCalcData data)
    {
        string Lines(Aion2EntityDirectory directory, int slot)
        {
            Aion2EquippedItem piece = directory.LocalEquipment.First(i => i.SlotIndex == slot);
            return $"+{piece.Enchant} {string.Join(" ", (piece.Stats ?? Array.Empty<Aion2RolledStat>()).Select(s => s.StatId + ":" + s.Value))} | {string.Join(" ", (piece.SkillBonuses ?? Array.Empty<Aion2SkillBonus>()).Select(b => (b.Extra ? "extra " : "") + b.SkillId + "+" + b.Level))}";
        }

        // reads a frame while the piece is worn among nine others
        Aion2EntityDirectory After(string hex, params Aion2EquippedItem[] piece)
        {
            var directory = new Aion2EntityDirectory();
            directory.SetLocalEquipment(piece.Concat(Enumerable.Range(20, 9).Select(slot => new Aion2EquippedItem(slot, 210330053 + slot))).ToList());
            new Aion2.Protocol.Aion2FrameDecoder(Aion2.Protocol.Aion2Protocol.Load(), directory).Decode(Convert.FromHexString(hex), new DateTime(2026, 12, 10, 11, 40, 2, DateTimeKind.Utc)).ToList();
            return directory;
        }

        bool Same(string what, string expected, string got)
        {
            Console.WriteLine($"  -> {what}: {expected == got}{(expected == got ? "" : $"{Environment.NewLine}     expected {expected}{Environment.NewLine}     got      {got}")}");
            return expected == got;
        }

        // 2026-12-23 23:13:32, the second earring of the login list: a 40 stands before the length of the crafter's name (elsewhere 00)
        bool ok = Same("a crafted piece with a flag before the crafter's name is read whole", "+20 1:16 318:47 317:23 200:31 128:36 | 11790000+1",
            Lines(After("11560000000000005D0D0D000027000069BC7D1201000000000000000B0C00000040044161687A00000000000000001400000000000000000000000000940000000C04C34D9C1E740001C34D9C1E850003C34D9C1EFF0001C34D9C1EC10001"
                + "353B0300000018050A0300000000000000000000000000040100100000003E012F0000003D0117000000C8001F000000040100000000003E01000000003D0100000000C8000000000001B0E6B3000101B0E6B300000180002400000000000000000000000000"), 12));

        // 2026-12-10 12:40:02, a skill line became another skill, every stat stayed
        ok &= Same("a skill line that becomes another skill is taken over", "+18 318:47 133:49 193:214 128:36 | 11740000+1",
            Lines(After("1B56030100CFCC0A0000780000F152FC1F0300000000000000013300000000000000000000000000003F000000E29B0D0000450000F152FC1F010000000000000012000000000000000000000000005900000101856E0E00004E000069BC7D1201000000000000000B0B"
                + "000000044161687A00000000000000001200000000000000000000000000900000000B04C47ACD1F680002C47ACD1FC10001C47ACD1F680003C47ACD1F740002353B030000001805010300000000000000000000000000043E012F000000850031000000C100D6000000"
                + "800024000000043E0100000000850000000000C10000000000800000000000016023B30001016023B30000000000003F03",
                new Aion2EquippedItem(11, 310230121, 18, Stats: new[] { new Aion2RolledStat(318, 47), new Aion2RolledStat(133, 49), new Aion2RolledStat(193, 214), new Aion2RolledStat(128, 36) }, SkillBonuses: new[] { new Aion2SkillBonus(11710000, 1) },
                    Stones: new[] { new Aion2Stone(104, 3), new Aion2Stone(193, 2), new Aion2Stone(104, 4), new Aion2Stone(116, 3) }, Uid: 0x00004E00000E6E85L)), 11));

        // 2026-12-21 19:26:45, the Philosopher's Stone gave a skill on a shield: it stands in a list of its own behind the extra stats
        Aion2EntityDirectory shield = After("1B560201014D97060000AA010051BC7D120100000000000000124D00000000000000000000000000000000000000000000000000000000062000000000400000000000000000000000000000000000000000000000000000000000353B0300000018050103000000000000"
            + "0000000000000003C8001A000000850033000000FF001C00000003C80000000000850000000000FF000000000001704AB3000101704AB30000000000000000010101E7080000B401002538DB0601000000000000000B020000000000000000000000001300000000BC02"
            + "0000000000000087000000020404E9AB1F74000104E9AB1FC1000204E9AB1F80000104E9AB1F800003353B0300000018050E03BC693001000000000000000000041A01BD0300000100170000002000BB0200009200AB020000041A01000000000100000000002000000000"
            + "0092000000000000000001D070AA000100003F03");
        ok &= Same("a skill of the Philosopher's Stone is read", "+19 282:957 1:23 32:699 146:683 | extra 11170000+1", Lines(shield, 2));
        Aion2EquippedItem worn = shield.LocalEquipment.First(i => i.SlotIndex == 2);
        GearRating? rating = GearScoring.Rate(data, "offhand", "gladiator", worn.ItemId, worn.Stats, worn.SkillBonuses, "en");
        return Same("and counts as its line, the rolled ones stay rolled", "used: 0 0 0 0 1", $"{(rating is { WisdomUsed: true } ? "used" : "free")}: {string.Join(" ", (rating?.Lines ?? Array.Empty<GearLine>()).Select(l => l.Wisdom ? 1 : 0))}") && ok;
    }

    /// <summary>The plan of a real Gladiator (24 December 2026): what every piece reaches, the changes in their order and what they bring.</summary>
    private static bool Plan(GearCalcData data)
    {
        (string Slot, int Index, int Item, (int Id, int Value)[] Stats, int Skill)[] worn =
        {
            ("weapon", 1, 110130104, new[] { (282, 1298), (1, 32), (317, 51), (146, 964), (32, 964), (28, 730) }, 0),
            ("offhand", 2, 115030053, new[] { (282, 957), (1, 23), (32, 699), (146, 683) }, 0),
            ("helm", 3, 210330053, new[] { (128, 39), (425, 208), (318, 49), (443, 202) }, 0),
            ("shoulder", 4, 210430053, new[] { (128, 32), (44, 1215), (318, 42), (255, 20) }, 11760000),
            ("torso", 5, 210120011, new[] { (128, 53), (28, 743), (442, 713), (307, 363) }, 11730000),
            ("pants", 6, 210230053, new[] { (442, 433), (193, 194), (128, 37), (318, 49) }, 0),
            ("gloves", 7, 210530053, new[] { (128, 29), (318, 37), (442, 323), (282, 686), (588, 188) }, 0),
            ("cape", 19, 210730053, new[] { (318, 35), (317, 19), (128, 23), (425, 141) }, 0),
            ("boots", 8, 210630053, new[] { (133, 47), (205, 847), (128, 25), (318, 37) }, 0),
            ("earring", 11, 310230121, new[] { (318, 61), (133, 63), (193, 253), (128, 47), (5, 10), (194, 63) }, 0),
            ("earring", 12, 310230121, Array.Empty<(int, int)>(), 0),
            ("necklace", 10, 310130095, new[] { (318, 56), (199, 125), (312, 35) }, 11720000),
            ("ring", 13, 310330097, new[] { (1, 8), (317, 21), (318, 49) }, 11170000),
            ("ring", 14, 310330097, new[] { (317, 21), (318, 50), (5, 11) }, 11100000),
            ("bracelet", 16, 310430068, new[] { (16, 6), (10, 6), (13, 6), (9, 6) }, 0),
        };
        GearPlan plan = MakePlan(data, worn);

        string pieces = string.Join(" ", plan.Pieces.Select(p => $"{p.Index}:{p.Now:0}"));
        bool reached = pieces == "1:99 2:78 3:88 4:70 5:67 6:47 7:100 19:52 8:39 11:45 10:12 13:49 14:42";
        bool total = Math.Round(plan.Now) == 61 && Math.Round(plan.Then) == 85;
        string steps = string.Join(" ", plan.Steps.Select(s => $"{s.Piece.Index}/{s.Line.StatId}>{s.Target.Token}:{s.From:0}-{s.To:0}"));
        bool order = steps == "10/199>CombatSpeed:12-35 13/317>11010000:49-71 14/317>11170000:42-65 4/11760000>HardHit:70-92 6/193>DamageRatio:47-69 8/133>Perfect:39-62 14/5>11010000:65-87 10/312>STR:35-56 11/133>MoveSpeed:45-64"
            + " 13/318>11100000:71-90 11/193>STR:64-82 5/307>WeaponAccuracy:67-82 10/11720000>AGI:56-70 19/128>HardHit:52-65 14/318>11290000:87-100 2/146>AmplifyAllDamage:78-88 13/1>11290000:90-100 5/11730000>WeaponFixingDamage:82-91";
        bool chance = plan.Steps.Count > 0 && Math.Abs(plan.Steps[0].Chance - 100 * 0.8 * 2000 / 79000) < 0.001 && Math.Abs(plan.Steps[7].Chance - 100 * 0.8 * 2000 / 86000) < 0.001 && Math.Abs(plan.Steps[1].Chance - 100 * 0.2 / 11) < 0.01 /* one of twelve skills is on the ring */
            && Math.Round(plan.Steps[0].Stones) == 49 && Math.Abs(plan.Steps[0].AnyChance - 100 * 0.8 * 18000 / 79000) < 0.001 && plan.Steps.All(s => s.AnyChance >= s.Chance) && Math.Round(plan.Steps[0].Worth) == 100 && Math.Round(plan.Weights.Of("necklace", "STR")) == 86 && Math.Round(plan.Weights.Of("weapon", "WeaponFixingDamage")) == 42;
        if (!reached || !order)
        {
            Console.WriteLine($"     pieces {pieces}{Environment.NewLine}     steps {steps}");
        }

        Console.WriteLine($"  -> the plan of a real character: every piece reaches what the draft says: {reached}, {plan.Now:0} % now and {plan.Then:0} % after {plan.Steps.Count} changes: {total}, the changes in their order: {order}, worth and chance: {chance}");
        return Belongs(data, plan) && Limit(data, worn) && Players(data, worn) && Guides(data, worn) && ByStones(data, worn) && reached && total && order && chance;
    }

    /// <summary>What belongs on a piece, one line for every place: the list in the window starts with it, and when the piece has all of it, it is finished.</summary>
    private static bool Belongs(GearCalcData data, GearPlan plan)
    {
        string Of(GearPlan from, string slot, int index, int places, IReadOnlyList<GearLine> lines)
        {
            HashSet<string> have = lines.Select(GearWeights.KeyOf).ToHashSet();
            return string.Join(" ", from.Belongs(slot, index, places, lines).OrderBy(k => k, StringComparer.Ordinal).Select(k => (have.Contains(k) ? "+" : "-") + k));
        }

        string Piece(GearPlan from, int index) => from.Pieces.First(x => x.Index == index) is var p ? Of(from, p.Slot, index, p.Item.Lines, p.Rating.Lines) : "";
        bool ok = true;
        void Same(string what, string expected, string got)
        {
            ok &= expected == got;
            if (expected != got)
            {
                Console.WriteLine($"     {what}: expected {expected}{Environment.NewLine}     {what}: got      {got}");
            }
        }

        Same("a finished helmet", "+Critical +DamageRatio +HardHit +WeaponAccuracy", Piece(plan, 3));
        GearPlan Helmet(params (int Id, int Value)[] stats) => MakePlan(data, new[] { ("helm", 3, 210330053, stats, 0) });
        string Swaps(GearPlan of) => string.Join(" ", of.Steps.Select(s => $"{s.Line.StatId}>{s.Target.Token}"));
        GearPlan RingPlan(int level20, int level16) => MakePlan(data, new[] { ("ring", 13, 310330097, new[] { (1, 14), (317, 21), (318, 49) }, 11170000) }, skill: id => id == 11290000 ? level16 : level20);
        string Ring(int level20, int level16) => MakePlan(data, new[] { ("ring", 13, 310330097, new[] { (317, 21), (318, 49), (5, 11) }, 11170000) }, skill: id => id == 11290000 ? level16 : level20) is var p ? Piece(p, 13) : "";
        Same("a helmet's poor critical hit goes for incoming healing", "128>AmplifyHpHealGet", Swaps(Helmet((128, 28), (425, 208), (318, 49), (443, 202))));
        Same("a helmet with incoming healing keeps it", "+AmplifyHpHealGet +DamageRatio +HardHit +WeaponAccuracy", Piece(Helmet((443, 202), (425, 208), (318, 49), (235, 1700)), 3));
        Same("an earring that lacks two, its extra line is not wanted", "+AGI +Critical -MoveSpeed -STR +WeaponAccuracy", Piece(plan, 11));
        Same("a cape whose poor critical hit goes", "+DamageRatio -HardHit +WeaponAccuracy +WeaponFixingDamage", Piece(plan, 19));
        Same("a ring with one of the skills for level 20", "-11010000 -11100000 +11170000 -11290000", Piece(plan, 13));
        Same("a ring whose skills are on level 20 already wants the one that is one short of level 16", "+11170000 -11290000 -STR", Ring(20, 15));
        Same("but not when the ring cannot bring it there", "+11170000 -STR", Ring(20, 13));
        string Rings(int level16) => string.Join(" ", MakePlan(data, new[]
        {
            ("ring", 13, 310330097, new[] { (1, 8), (317, 21), (318, 49) }, 11170000), ("ring", 14, 310330097, new[] { (317, 21), (318, 50), (5, 11) }, 11100000), ("cape", 19, 210730053, new[] { (318, 35), (317, 19), (128, 23), (425, 141) }, 0),
        }, skill: id => id == 11290000 ? level16 : 20).Steps.Select(s => s.Piece.Index + ">" + s.Target.Token));
        Same("two rings cannot bring a skill from 13 to 16", "19>HardHit 14>STR", Rings(13));
        Same("from 14 both of them do, after the required line of the cape", "19>HardHit 14>11290000 13>11290000 14>STR", Rings(14));
        Same("from 15 one is enough", "19>HardHit 14>11290000 14>STR", Rings(15));
        Same("and when that is reached too, only the stat", "+11170000 -STR", Ring(20, 16));
        Same("while a skill is below its level the ring wants it", "317>11010000 318>11100000", Swaps(RingPlan(19, 13)));
        Same("a weapon with a wanted extra line", "+AdditionalHitRate +AmplifyAllDamage +AmplifyWeaponDamage +CombatSpeed +STR +WeaponFixingDamage", Piece(plan, 1));
        GearPlan after = MakePlan(data, new[] { ("cape", 19, 210730053, new[] { (318, 35), (317, 19), (443, 150), (425, 141) }, 0) });
        Same("the cape after the swap", "+DamageRatio +HardHit +WeaponAccuracy +WeaponFixingDamage", Piece(after, 19));
        Same("a weapon that is not known, in the guide's order", "-AmplifyAllDamage -AmplifyWeaponDamage -CombatSpeed -STR -WeaponFixingDamage", Of(plan, "weapon", 99, 5, Array.Empty<GearLine>()));

        bool finished = after.Steps.Count == 0 && plan.Pieces.All(p => Piece(plan, p.Index).Count(c => c == '-') == plan.Steps.Count(s => s.Piece == p));
        Console.WriteLine($"  -> what belongs on a piece, a line for every place: {ok}, a piece that has all of it has nothing to swap and the other way round: {finished}");
        return ok && finished;
    }

    /// <summary>At the limit of accuracy and critical hit attack comes first; the plan gives such lines away only while the character stays at the limit.</summary>
    private static bool Limit(GearCalcData data, (string Slot, int Index, int Item, (int Id, int Value)[] Stats, int Skill)[] worn)
    {
        string Order(string slot, double accuracy, double critical) => string.Join(" ", data.For("gladiator", t => t == "WeaponAccuracy" ? accuracy : critical, guide: "wakayashi").Prios[slot].List.Select(g => string.Join("/", g)));
        const string helmet = "AmplifyHpHealGet WeaponAccuracy Critical WeaponFixingDamage 11780000 11750000", necklace = "WeaponAccuracy/AGI Critical/AGI WeaponFixingDamage";
        bool order = Order("helm", 1399, 1499) == helmet && Order("helm", 1400, 1500) == "AmplifyHpHealGet WeaponFixingDamage 11780000 11750000 WeaponAccuracy Critical" && Order("helm", 1400, 1499) == "AmplifyHpHealGet Critical WeaponFixingDamage 11780000 11750000 WeaponAccuracy"
            && Order("necklace", 1399, 1499) == necklace && Order("necklace", 1400, 1499) == "AGI Critical/AGI WeaponFixingDamage WeaponAccuracy" && Order("necklace", 1400, 1500) == "WeaponFixingDamage WeaponAccuracy/AGI Critical/AGI"
            && Order("weapon", 1400, 1500) == Order("weapon", 0, 0) && Order("ring", 1400, 1500) == Order("ring", 0, 0);

        // the stat window's sums: accuracy 318 x (1 + 427), critical hit 128 x (1 + 429)
        double? Total(string token, IReadOnlyDictionary<int, int> s) => token == "WeaponAccuracy" ? s[318] * (1 + s[427] / 10000.0) : s[128] * (1 + s[429] / 10000.0);
        (GearPlan Plan, double Accuracy, double Critical, int Given) At(int accuracy, int critical)
        {
            var stats = new Dictionary<int, int> { [318] = accuracy, [427] = 1000, [128] = critical, [429] = 1000, [5] = 100 };
            GearPlan plan = MakePlan(data, worn, reserve: new GearReserve(data, stats, Total), own: t => Total(t, stats));
            var given = plan.Steps.Select(x => x.Line).Where(l => data.CapsOf(l.Token).Length > 0).ToList();
            foreach (GearLine l in given)
            {
                stats[l.StatId] -= (int)l.Raw;
                foreach (int id in l.Token == "AGI" ? new[] { 427, 429 } : Array.Empty<int>())
                {
                    stats[id] -= (int)l.Raw * 10;
                }
            }

            return (plan, Total("WeaponAccuracy", stats)!.Value, Total("Critical", stats)!.Value, given.Count);
        }

        var plenty = At(3000, 3000);
        var tight = At(1310, 1400);  // 1,441 and 1,540: room for one line each
        var none = At(1273, 1364);   // 1,400.3 and 1,500.4: nothing to give away
        bool reserve = plenty.Given > tight.Given && tight.Given is > 0 and <= 2 && tight is { Accuracy: >= 1400, Critical: >= 1500 } && none.Given == 0 && none.Plan.Steps.Count > 0
            && plenty.Plan.Steps.Any(x => x.Target.Token == "WeaponFixingDamage");
        Console.WriteLine($"  -> at the limit attack comes before accuracy and critical hit, below it the order stays: {order}, a line is given away only while the limit is kept ({plenty.Given}, {tight.Given}, {none.Given}): {reserve}");
        return order && reserve;
    }

    /// <summary>PvP is a list of its own: other wishes than against bosses, without Ludra's limits, and the PvE list stays as it is.</summary>
    private static bool Players(GearCalcData data, (string Slot, int Index, int Item, (int Id, int Value)[] Stats, int Skill)[] worn)
    {
        double? Plenty(string token) => 9999;
        GearCalcData pve = data.For("gladiator", Plenty, guide: "wakayashi"), pvp = data.For("gladiator", Plenty, pvp: true);
        string List(GearCalcData d, string slot) => string.Join(" ", d.Prios[slot].List.Select(g => string.Join("/", g)));
        bool own = data.PriosPvp.Count == data.Prios.Count && data.PriosPvp.Keys.All(data.Prios.ContainsKey) && data.Prios.Keys.Count(s => List(pve, s) != List(pvp, s)) >= 8;
        bool limits = pvp.Caps.Count == 0 && !pvp.AtCap("WeaponAccuracy", Plenty) && pve.AtCap("WeaponAccuracy", Plenty) && data.Caps.Count > 0;
        bool classes = data.Classes.Keys.All(c => new GearWeights(data.For(c, pvp: true), "dark", c).Overall is var o && o.Any() && o.All(w => w.Worth is > 0 and <= 100));
        GearPlan plan = MakePlan(pvp, worn);
        bool changes = plan.Steps.Count > 0 && plan.Then > plan.Now;
        Console.WriteLine($"  -> PvP has a list of its own for every slot: {own}, without Ludra's limits: {limits}, wishes for every class: {classes}, a plan of its own ({plan.Now:0} % now, {plan.Then:0} % after {plan.Steps.Count} changes): {changes}");
        return own && limits && classes && changes;
    }

    /// <summary>The guides to choose from: every one has wishes and a plan of its own for every class, an unknown key falls back to the first one, and the limits only stay in PvE.</summary>
    private static bool Guides(GearCalcData data, (string Slot, int Index, int Item, (int Id, int Value)[] Stats, int Skill)[] worn)
    {
        string List(GearCalcData d) => string.Join(";", d.Prios.OrderBy(p => p.Key).Select(p => p.Key + ":" + string.Join(" ", p.Value.List.Prepend(p.Value.Must).Select(g => string.Join("/", g)))));
        bool first = data.GuideOf(false, "")?.Key == "top" && data.GuideOf(true, "")?.Key == "abyss" && data.GuideOf(false, "abyss")?.Key == "top" && data.GuideOf(false, "wakayashi")?.Key == "wakayashi" && data.GuideOf(true, "own")?.Key == "own"
            && List(data.For("cleric", guide: "gone")) == List(data.For("cleric"));
        bool own = data.Guides.Count(g => !g.Pvp) >= 7 && data.Guides.Count(g => g.Pvp) >= 3 && data.Classes.Keys.All(c => data.Guides.Select(g => List(data.For(c, pvp: g.Pvp, guide: g.Key))).Distinct().Count() == data.Guides.Count);
        bool wishes = data.Classes.Keys.All(c => data.Guides.All(g => data.For(c, pvp: g.Pvp, guide: g.Key) is var d && d.Prios.Count == data.Prios.Count && (d.Caps.Count == 0) == g.Pvp
            && new GearWeights(d, "light", c).Overall.ToList() is { Count: > 5 } all && all.All(w => w.Worth is > 0 and <= 100)));
        bool plans = data.Guides.All(g => MakePlan(data.For("gladiator", pvp: g.Pvp, guide: g.Key), worn) is { Steps.Count: > 0 } plan && plan.Then > plan.Now);
        bool words = data.Guides.All(g => g.Date.Length == 10 && (g.Key == "own" || g.Key is "abyss" or "top" && data.Classes.Keys.All(c => g.Players.GetValueOrDefault(c) >= 9) || g.Url.StartsWith("https://", StringComparison.Ordinal)));
        Console.WriteLine($"  -> the guides ({data.Guides.Count}): the first one counts until another is chosen: {first}, each has a list of its own for every class: {own}, with wishes for every slot and the limits only in PvE: {wishes}, a plan: {plans}, link and date: {words}");
        return first && own && wishes && plans && words;
    }

    /// <summary>The order by stones: every step is the best that is left, every target can come, the Philosopher's Stone line and the limits stay; by damage only in PvE and for a class the stat calculator knows.</summary>
    private static bool ByStones(GearCalcData data, (string Slot, int Index, int Item, (int Id, int Value)[] Stats, int Skill)[] worn)
    {
        // a Gladiator's raw stats: attack, its bonus, the damage and critical damage boosts, accuracy and critical hit
        var stats = new Dictionary<int, int> { [19] = 600, [317] = 900, [31] = 700, [33] = 500, [32] = 3000, [425] = 2500, [28] = 4000, [44] = 8000, [442] = 3000, [443] = 1000, [318] = 3000, [128] = 3000 };
        double? Total(string token, IReadOnlyDictionary<int, int> s) => token == "WeaponAccuracy" ? s[318] * (1 + s.GetValueOrDefault(427) / 10000.0) : s[128] * (1 + s.GetValueOrDefault(429) / 10000.0);
        double? Own(string token) => Total(token, stats);
        GearReserve Reserve() => new(data, stats, Total);
        GearCalcData pve = data.For("gladiator", Own, guide: "wakayashi"), pvp = data.For("gladiator", Own, pvp: true);
        GearPlan plan = MakePlan(data, worn, reserve: Reserve(), own: Own);
        GearStonePlan Make(GearCalcData d, GearPlan p, IReadOnlyDictionary<int, int>? s, bool players) => GearStonePlan.Make(d, "gladiator", p, s, players ? null : Reserve(), t => d.AtCap(t, Own), players);

        GearStonePlan damage = Make(pve, plan, stats, false);
        bool order = damage.ByDamage && damage.Steps.Count > 3 && damage.Steps.All(s => s.Gain >= 0.25 && s.Chance is > 0 and <= 80 && s.Targets.Count > 0 && Math.Abs(s.PerTen - s.Gain * s.Chance / 10) < 1e-9)
            && Sorted(damage) && Sorted(Make(pvp, MakePlan(pvp, worn), stats, true));
        bool Sorted(GearStonePlan p) => p.Steps.Zip(p.Steps.Skip(1)).All(x => x.First.PerTen >= x.Second.PerTen);
        bool stays = damage.Steps.All(s => !s.Line.Wisdom) && damage.Steps.GroupBy(s => (s.Piece, s.Line.StatId, s.Line.Token)).All(g => g.Count() == 1);
        bool keep = Make(pve, plan, stats, false).Steps.All(s => s.Targets.All(t => s.Piece.Item.Pool.Any(p => p.Token == t.Token)));
        GearPlan pvpPlan = MakePlan(pvp, worn);
        GearStonePlan none = Make(pve, plan, null, false), players = Make(pvp, pvpPlan, stats, true);
        // whatever the other order changes is changed here, too (2026-12-30: pieces counted as done, their points were those after the other plan)
        bool same = pvpPlan.Steps.Select(s => s.Piece.Index).Distinct().All(i => players.Steps.Any(s => s.Piece.Index == i)) && players.Steps.Count >= pvpPlan.Steps.Count * 2 / 3;
        bool points = same && none is { ByDamage: false, Steps.Count: > 0 } && players is { ByDamage: false, Steps.Count: > 0 } && none.Steps.Concat(players.Steps).All(s => s.Gain >= GearPlan.LeastGain && s.Targets.All(t => s.Piece.Wanted.Contains(t.Token)));

        // nothing to give away: accuracy and critical hit are exactly at the limit
        var atLimit = new Dictionary<int, int>(stats) { [318] = 1400, [128] = 1500 };
        GearStonePlan tight = GearStonePlan.Make(pve, "gladiator", plan, atLimit, new GearReserve(data, atLimit, Total), t => pve.AtCap(t, x => Total(x, atLimit)), false);
        bool limit = tight.Steps.All(s => data.CapsOf(s.Line.Token).Length == 0) && damage.Steps.Any(s => data.CapsOf(s.Line.Token).Length > 0);
        Console.WriteLine($"  -> the order by stones: the best step first: {order}, the Philosopher's Stone line stays and no line goes twice: {stays}, every target can come: {keep}, without stats and in PvP by points: {points}, the limits stay: {limit}");
        return order && stays && keep && points && limit;
    }

    private static GearPlan MakePlan(GearCalcData data, IEnumerable<(string Slot, int Index, int Item, (int Id, int Value)[] Stats, int Skill)> worn, string classKey = "gladiator", GearReserve? reserve = null, Func<string, double?>? own = null, Func<int, int?>? skill = null)
    {
        data = data.For(classKey, own, skill, guide: "wakayashi"); // the figures of the checks are those of this guide; data of a chosen guide stays as it is
        return GearPlan.Make(data, "light", classKey, worn.Select(w => (w.Slot, w.Index, w.Item, GearScoring.Rate(data, w.Slot, classKey, w.Item, w.Stats.Select(s => new Aion2RolledStat(s.Id, s.Value)).ToArray(),
            w.Skill == 0 ? null : new[] { new Aion2SkillBonus(w.Skill, 1) }, "en"))), reserve);
    }

    /// <summary>What the plan leaves out: the extra line of the Philosopher's Stone, blue pieces and spirit-forged ones (their lines cannot go on), unknown pieces and a character without lines; the data the guide's notes gave.</summary>
    private static bool Limits(GearCalcData data)
    {
        GearRating? shoulder = GearScoring.Rate(data, "shoulder", "gladiator", 210430053, new[] { new Aion2RolledStat(128, 32), new Aion2RolledStat(44, 1215), new Aion2RolledStat(318, 42), new Aion2RolledStat(255, 20) }, new[] { new Aion2SkillBonus(11760000, 1) }, "en");
        bool extra = shoulder is { WisdomUsed: true } && shoulder.Lines.Select(l => l.Wisdom).SequenceEqual(new[] { false, false, false, true, false });
        // two lines the guide does not want: worth changing on a gold piece of any level, never on a blue one
        GearPlan Gloves(Func<int, GearItem, bool> which) => MakePlan(data, new[] { ("gloves", 7, data.Items.First(i => i.Value is { Slot: "gloves", Lines: > 0 } && which(i.Key, i.Value)).Key, new[] { (193, 100), (199, 50) }, 0) });
        GearPlan blue = Gloves((id, _) => Aion2ItemNames.GradeOf(id) == 3);
        const int spiritForged = 110530047;
        bool level = blue is { Steps.Count: 0, Pieces.Count: 0 } && new[] { 36, 70, 86 }.All(at => Gloves((id, i) => Aion2ItemNames.GradeOf(id) == 4 && i.Level >= at) is { Steps.Count: > 0, Pieces.Count: 1 } gold && gold.Then > gold.Now)
            && data.Items.Any(i => i.Value.Level < 45 && data.Carries(i.Key)) && data.DeadEnd(spiritForged) && !data.Carries(spiritForged) && data.Items.Keys.All(id => data.Carries(id) != data.DeadEnd(id));
        GearPlan none = MakePlan(data, new[] { ("gloves", 7, 1, new[] { (193, 100) }, 0), ("cape", 19, 210730053, Array.Empty<(int, int)>(), 0) });
        bool empty = none is { Now: 0, Then: 0, Pieces.Count: 0, Steps.Count: 0 };
        bool classes = data.Classes.Keys.All(c => new GearWeights(data.For(c, guide: "wakayashi"), "dark", c) is var w && w.Overall.Any() && w.Overall.All(o => o.Worth is > 0 and <= 100) && w.Goals("weapon").Count > 0 && w.Goals("ring") is var ring && ring.Count(g => GearWeights.IsSkill(g.Key)) >= 4 && ring.All(g => g.Key == "STR" || data.Items[310330097].SkillPool(data.Classes[c]).Any(p => p.Token == g.Key))
            && w.Goals("helm").Count(g => data.Items[210330053].SkillPool(data.Classes[c]).Any(p => p.Token == g.Key)) == 2 && (w.Goals("offhand").Count > 0) == (data.Classes[c].Offhand.Length > 0));
        // the attribute precision raises accuracy and critical hit and nothing else: it has reached the limit only when both have
        bool At(string token, double? accuracy, double? critical) => data.AtCap(token, t => t == "WeaponAccuracy" ? accuracy : t == "Critical" ? critical : null);
        bool cap = At("WeaponAccuracy", 1400, 0) && !At("WeaponAccuracy", 1399, 9999) && At("Critical", 0, 1727) && !At("Critical", 9999, null) && At("AGI", 1606, 1727) && !At("AGI", 1606, 1499) && !At("AGI", 1399, 1727) && !At("STR", 1606, 1727);
        Console.WriteLine($"  -> a stat that has reached the guide's limit is known, the attribute precision when both its stats have: {cap}");
        bool notes = data.Caps.GetValueOrDefault("WeaponAccuracy") == 1400 && data.Caps.GetValueOrDefault("Critical") == 1500 && data.ResetCost.GetValueOrDefault(4) is [300000, 3];
        Console.WriteLine($"  -> the extra line of the Philosopher's Stone is known and stays: {extra}, lines are changed on gold pieces of every level, not on blue or spirit-forged ones: {level}, nothing to rate gives an empty plan: {empty}, every class has its wishes: {classes}, the guide's limits and the reset cost: {notes}");
        return extra && level && empty && classes && notes && cap;
    }
}
