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

        ok &= chances && bestGloves && chain && tiers && rolls && rated && wisdom;
        Console.WriteLine($"  -> {(ok ? "OK" : "FAILED")}");
        return ok;
    }
}
