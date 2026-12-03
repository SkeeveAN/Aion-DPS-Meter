using AionDPS.Aion2;

namespace AionDPS.Combat;

/// <summary>The gear calculator: the data file reads, the chances add up to 100 %, the notes of the pieces follow the rules (crafted 102 = S+, Ludra 102 and a drop of 86 = S) and a rated piece of the user's screenshots comes out as it should.</summary>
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
        bool bestGloves = data.Best.TryGetValue("light", out var light) && light.TryGetValue("gladiator", out var gladiator) && gladiator.GetValueOrDefault("gloves") == 210530040;
        bool chain = data.Chains.TryGetValue("light", out var chains) && chains.TryGetValue("gloves", out var steps) && steps.Count == 6 && steps[^1].Ids.Contains(210530040) && steps[0].Level == 62;
        Console.WriteLine($"  -> data: {data.Items.Count} items, {data.Stats.Count} stats, chances add up to 100 % in every pool: {chances}, best gloves of a light Gladiator: {bestGloves}, craft chain of six steps: {chain}");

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

        ok &= chances && bestGloves && chain && tiers && rolls && rated && wisdom && read && replaced && lineRead && lineApplied;
        Console.WriteLine($"  -> {(ok ? "OK" : "FAILED")}");
        return ok;
    }
}
