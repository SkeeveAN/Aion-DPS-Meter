using AionDPS.History;

namespace AionDPS.Combat;

/// <summary>The steps of a character out of its snapshots: real ones are found, one per slot and day; what goes back to what it was (as the real logs have it) is none.</summary>
public static class SelfCheckSteps
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Steps of a character (pieces, enchantments, boards):");
        DateTime t = new(2026, 12, 1, 18, 0, 0);
        GameLog.Snapshot At(double hours, string equip, string boards = "11:5;", int power = 200_000, int gear = 3000) => new(t.AddHours(hours), gear, power, equip, boards);
        string Told(params GameLog.Snapshot[] log) => string.Join(" ", CharacterSteps.Of("A", log).Select(s => $"{s.Kind}:{s.Place}:{s.OldItem}+{s.OldValue}>{s.NewItem}+{s.NewValue}"));
        bool ok = true;
        void Same(string what, string wanted, string got)
        {
            ok &= wanted == got;
            Console.WriteLine($"  -> {what}: {wanted == got}{(wanted == got ? "" : $" (wanted \"{wanted}\", got \"{got}\")")}");
        }

        Same("nothing before the first look", "", Told(At(0, "1:100:5;")));
        Same("several enchantments of a day are one step", "Enchant:1:100+5>100+9", Told(At(0, "1:100:5;"), At(1, "1:100:7;"), At(2, "1:100:9;")));
        Same("on two days they are two, newest first", "Enchant:1:100+7>100+9 Enchant:1:100+5>100+7", Told(At(0, "1:100:5;"), At(1, "1:100:7;"), At(24, "1:100:9;")));
        Same("another piece, a slot used for the first time, a board", "Gear:1:100+5>200+0 Gear:22:0+0>300+1 Board:11:0+5>0+8", Told(At(0, "1:100:5;"), At(1, "1:200:0;22:300:1;", "11:8;")));
        Same("an enchantment sent as 0 over midnight", "", Told(At(0, "1:100:20;"), At(5, "1:100:0;"), At(15, "1:100:20;")));
        Same("the same at the end of the log", "", Told(At(0, "1:100:20;"), At(5, "1:100:0;")));
        Same("a piece worn for a fight", "", Told(At(0, "1:100:5;"), At(1, "1:200:0;"), At(3, "1:100:5;")));
        Same("a piece taken off, a look without pieces", "", Told(At(0, "1:100:5;2:50:1;"), At(1, "1:100:5;"), At(2, "", ""), At(3, "1:100:5;2:50:1;")));

        string Power(params GameLog.Snapshot[] log) => string.Join(" ", CharacterSteps.Steady(log).Select(s => s.CombatPower));
        Same("the combat power of an equalised place goes, in the middle and at the end", "200000 0 0 201000 0", Power(At(0, ""), At(1, "", power: 363_817), At(2, "", power: 405_617), At(3, "", power: 201_000), At(4, "", power: 405_617)));
        Same("a real jump that stays is kept", "200000 300000 301000", Power(At(0, ""), At(1, "", power: 300_000), At(20, "", power: 301_000)));
        Same("what a day brought", "3000>3010 200000>202000", string.Join(" ", CharacterSteps.Days("A", new[] { At(0, ""), At(24, "", power: 0, gear: 3005), At(25, "", power: 202_000, gear: 3010) }).Select(d => $"{d.OldGear}>{d.NewGear} {d.OldPower}>{d.NewPower}")));
        string Line(bool power, params GameLog.Snapshot[] log) => string.Join(" ", CharacterSteps.Daily(log, power).Select(d => $"{d.At:dd}:{d.Value}"));
        GameLog.Snapshot[] days = { At(0, "", gear: 3000), At(1, "", power: 0, gear: 2900), At(2, "", gear: 3020), At(24, "", gear: 2800), At(25, "", power: 210_000, gear: 3030), At(48, "", power: 0, gear: 3040) };
        Same("the time line: the first look, then the last one of each day", "01:3000 01:3020 02:3030 03:3040", Line(false, days));
        Same("a day without a known combat power has none", "01:200000 01:200000 02:210000", Line(true, days));
        Same("one look is one value", "01:3000", Line(false, At(0, "")));
        return ok;
    }
}
