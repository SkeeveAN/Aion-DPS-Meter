using AionDPS.Aion2;
using static AionDPS.Combat.InventoryFrames;

namespace AionDPS.Combat;

/// <summary>
/// What the player owns, read from the game's messages. The cases of 28 December 2026: after a sort the program took the 17 places the game named for the whole inventory and lost 40 stacks, among them all
/// 122 Hidden Cube keys, so sound and map stayed off beside a cube; and the list at login was read with holes (421 of 465 records).
/// </summary>
public static class SelfCheckStock
{
    private const int Key = 630900003, Scroll = 531060026, Potion = 530126004, Gloves = 210560023, Kinah = 930100001, Coin = 930100003;

    public static bool Run()
    {
        Console.WriteLine("[selftest] Stock (list at login, sorts, moves between the containers):");
        DateTime t = new(2026, 12, 28, 18, 50, 27, DateTimeKind.Local);
        bool ok = true;
        void Check(string what, bool right, string seen = "")
        {
            Console.WriteLine($"  -> {what}: {right}{(right || seen.Length == 0 ? "" : $" ({seen})")}");
            ok &= right;
        }

        long Inventory(int item) => Aion2Stock.Count(item, StockSources.Inventory);
        long Storage(int item) => Aion2Stock.Count(item, StockSources.CharacterStorage);
        long Account(int item) => Aion2Stock.Count(item, StockSources.AccountStorage);

        // the byte in front of a record is the last one of the record before it, whatever that is
        Aion2Stock.Reset();
        Aion2Stock.NoteSnapshot(Login(new Row(0, 1, 4, Gloves, 1, GearRest: 0x50), new Row(0, 1, 5, Scroll, 583), new Row(0, 1, 6, Gloves, 1, Id: 77, GearRest: 2), new Row(0, 1, 7, Potion, 9)), t);
        Check("login: a record that follows gear is read too", Inventory(Scroll) == 583 && Inventory(Potion) == 9 && Inventory(Gloves) == 2, $"{Inventory(Scroll)} scrolls, {Inventory(Potion)} potions");

        // the account storage has more than 256 places
        Aion2Stock.Reset();
        Aion2Stock.NoteSnapshot(Login(new Row(0, AccountStorage, 3, Potion, 7), new Row(0, AccountStorage, 259, Scroll, 4)), t);
        Check("login: place 259 of the account storage is not place 3", Account(Potion) == 7 && Account(Scroll) == 4, $"{Account(Potion)} and {Account(Scroll)}");

        // 28.12.2026 18:51:57: Kinah goes from place 17 to place 1, everything between moves up by one, the places from 18 on stay as they are and are not named
        Aion2Stock.Reset();
        var bag = new List<Row>();
        for (int place = 1; place <= 16; place++)
        {
            bag.Add(new Row(0, 1, place, Coin, 100 + place, Id: 500 + place));
        }

        bag.Add(new Row(0, 1, 17, Kinah, 12_000, Id: 600));
        bag.AddRange(new[] { new Row(0, 1, 40, Scroll, 676, Id: 640), new Row(0, 1, 56, Key, 100, Id: 656), new Row(0, 1, 57, Key, 18, Id: 657), new Row(0, 1, 58, Key, 4, Id: 658), new Row(0, CharacterStorage, 0, Potion, 5) });
        Aion2Stock.NoteSnapshot(Login(bag.ToArray()), t);
        var sorted = new List<Row> { new(1, 1, 1, Kinah, 12_000, Id: 600) };
        for (int place = 1; place <= 16; place++)
        {
            sorted.Add(new Row(1, 1, place + 1, Coin, 100 + place, Id: 500 + place));
        }

        Aion2Stock.NoteChange(Change(sorted.ToArray()), t.AddSeconds(90));
        long coins = Enumerable.Range(1, 16).Sum(n => 100L + n);
        Check("a sort names only the places with a new content, the others keep theirs", Aion2Stock.CubeKeys() == 122 && Inventory(Scroll) == 676 && Inventory(Kinah) == 12_000 && Inventory(Coin) == coins && Storage(Key) == 0 && Storage(Potion) == 5,
            $"{Aion2Stock.CubeKeys()} keys of 122, {Inventory(Scroll)} scrolls of 676, {Storage(Key)} keys in the storage");

        // the places at the end that a sort empties are not named either: the stack tells by its number that it is the same one
        Aion2Stock.NoteSnapshot(Login(bag.ToArray()), t.AddSeconds(95));
        Aion2Stock.NoteChange(Change(new Row(1, 1, 18, Key, 100, Id: 656), new Row(1, 1, 19, Key, 18, Id: 657), new Row(1, 1, 20, Key, 4, Id: 658)), t.AddSeconds(100));
        Check("a stack that moved up is not counted twice", Aion2Stock.CubeKeys() == 122, $"{Aion2Stock.CubeKeys()} keys of 122");

        // putting gear away names only its place in the storage, taking it out only the one in the inventory
        Aion2Stock.NoteChange(Change(new Row(0, 1, 61, Gloves, 1, Id: 900, GearRest: 0)), t.AddSeconds(110));
        Aion2Stock.NoteChange(Change(new Row(1, AccountStorage, 98, Gloves, 1, Id: 900, GearRest: 0)), t.AddSeconds(120));
        bool away = Inventory(Gloves) == 0 && Account(Gloves) == 1;
        Aion2Stock.NoteChange(Change(new Row(1, 1, 62, Gloves, 1, Id: 900, GearRest: 0)), t.AddSeconds(130));
        Check("gear put into a storage leaves the inventory, and the other way round", away && Inventory(Gloves) == 1 && Account(Gloves) == 0, $"{Inventory(Gloves)} in the inventory, {Account(Gloves)} in the storage");

        // a term is found behind a mark too, and stays when the number of pieces changes
        long past = DateTimeOffset.UtcNow.AddDays(-1).ToUnixTimeMilliseconds(), soon = DateTimeOffset.UtcNow.AddDays(5).ToUnixTimeMilliseconds();
        Aion2Stock.Reset();
        Aion2Stock.NoteSnapshot(Login(new Row(0, 1, 1, Key, 6, Id: 1, Expires: past, Mark: 2), new Row(0, 1, 2, Key, 3, Id: 2, Expires: soon)), t);
        Aion2Stock.NoteChange(Change(new Row(1, 1, 1, Key, 5, Id: 1, Expires: past, Mark: 2)), t.AddSeconds(10));
        Check("keys whose term has run out do not count, also behind a mark", Aion2Stock.CubeKeyCounts() == (3, 5), $"{Aion2Stock.CubeKeyCounts()}");

        Aion2Stock.Reset();
        return ok;
    }
}
