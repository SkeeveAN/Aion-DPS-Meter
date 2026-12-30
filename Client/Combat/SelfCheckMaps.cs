using AionDPS.Aion2.Protocol;

namespace AionDPS.Combat;

/// <summary>The maps of the pet map: the open maps by their zone, the instance maps by the zone id of the instance, and the world -> map mapping of an instance.</summary>
public static class SelfCheckMaps
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Maps (open world and instances):");
        bool open = Aion2Maps.OfZone(1010)?.Key == "verteron" && Aion2Maps.OfZone(1110)?.Key == "altgard" && Aion2Maps.All.Count == 5;
        Console.WriteLine($"  -> open maps by zone: {open}; the instances are not part of the open maps: {Aion2Maps.All.All(m => !m.Instance)}");

        // the Lower Abyss (A) and the Outer Abyss (D, open since 24 November 2026): their own maps with the names the user chose, the spawn points of the pet monsters on land
        var lower = Aion2Maps.All.FirstOrDefault(m => m.Key == "abyss");
        var outer = Aion2Maps.All.FirstOrDefault(m => m.Key == "abyss_outer");
        int onMap = 0, onLand = 0;
        if (outer is not null)
        {
            foreach ((int _, float x, float y) in Aion2Maps.PointsOf(outer, Aion2Pets.AllPetIds.ToHashSet()))
            {
                (double px, double py) = Aion2Maps.ToNative(outer, x, y);
                onMap += px > 0 && py > 0 && px < outer.Tile * outer.Grid && py < outer.Tile * outer.Grid ? 1 : 0;
                onLand += 1;
            }
        }

        bool abyss = lower?.NameIn("de") == "Unteres Abyss" && outer?.NameIn("de") == "Äußeres Abyss" && outer.Table.EndsWith("Abyss_Reshanta_D", StringComparison.Ordinal) && onLand > 500 && onMap == onLand;
        Console.WriteLine($"  -> Lower Abyss '{lower?.NameIn("de")}', Outer Abyss '{outer?.NameIn("de")}' with {onLand} pet spawn points, all inside the map: {abyss}");

        // the Middle Abyss (C, open since 30 December 2026, zone 22): its map with all its pets' spawn points on it, its regions in the pet list and its bosses among the bosses a fight is recognised by
        var middle = Aion2Maps.OfZone(22);
        var middlePoints = middle is null ? new() : Aion2Maps.PointsOf(middle, Aion2Pets.AllPetIds.ToHashSet()).Select(p => Aion2Maps.ToNative(middle, p.Item2, p.Item3)).ToList();
        double middleSide = middle is null ? 0 : middle.Tile * middle.Grid;
        bool middleMap = middle?.Key == "abyss_middle" && middle.NameIn("de") == "Mittleres Abyss" && middlePoints.Count > 1000 && middlePoints.All(p => p.Item1 > 0 && p.Item2 > 0 && p.Item1 < middleSide && p.Item2 < middleSide)
            && System.IO.File.Exists(System.IO.Path.Combine(Aion2Maps.TileFolder(middle), "1_1.jpg"));
        bool middleBosses = new[] { 2600479, 2600480, 2600520, 2600521, 2600522 }.All(id => Aion2BossCatalog.Find(id) is not null);
        abyss &= middleMap && middleBosses && Aion2Maps.OfZone(190) is null;
        Console.WriteLine($"  -> Middle Abyss '{middle?.NameIn("de")}' with {middlePoints.Count} pet spawn points, all inside the map: {middleMap}; its bosses are known: {middleBosses}");

        // zone ids of instances: the Ferocious Horn Den (600091..93) and the Dungeon_L_0010 (210010); a zone the files do not know has no map
        var horn = Aion2Maps.OfZone(600092);
        bool zones = horn?.Key == "HornCave" && horn.Instance && Aion2Maps.OfZone(210010)?.Key == "Dungeon_L_0010" && Aion2Maps.OfZone(600999) is null && Aion2Maps.OfZone(210019) is null;
        Console.WriteLine($"  -> instance zones: Horn Den {horn?.Key}, Dungeon_L_0010 {Aion2Maps.OfZone(210010)?.Key}, unknown zone none, an instance without pet monsters (Dungeon_L_0019) has no map: {zones}");

        // the world -> map pixel: a monster of the Horn Den (about (-5225, 10748)) lies on the floor mask of the map (the build's own check found 85 % of its spawn points there)
        bool mapped = false;
        if (horn is not null)
        {
            (double px, double py) = Aion2Maps.ToNative(horn, -5225, 10748);
            double whole = horn.Tile * horn.Grid;
            mapped = px > 0 && py > 0 && px < whole && py < whole;
            Console.WriteLine($"  -> Horn Den world (-5225, 10748) -> pixel ({px:0}, {py:0}) of {whole:0}: inside {mapped}");
        }

        // the pet monsters of an instance: its spawn tables (one per difficulty) give the points, a place of two difficulties once
        bool points = horn is not null && Aion2Maps.PointsOf(horn, Aion2Pets.AllPetIds.ToHashSet()).Count > 0;
        Console.WriteLine($"  -> pet spawn points in the Horn Den: {points}");

        // the labels on the cards of the Black Cloud shop: the special tab of 11 October, its pets on the places the picture of that shop shows them
        // (bat upper row right, then the lower row: Krall fighter, bee, slime, floater), and the clicks on the tabs and the cross of that picture
        const string ShopFrame = "9156650A6AB1010068CADF1F0100000000000000025DA086010000000000701101000000000055BBB10100DFCADF1F0100000000000000005DA086010000000000905F010000000000C2AD010081C0D11F0100000000000000005D007C92000000000000D683000000000020B10100A356F11F0100000000000000005D60350100000000007016010000000000AAB10100ABCADF1F0100000000000000015DA0860100000000008038010000000000551FB10100A156F11F0100000000000000005D60350100000000007016010000000000EEAD0100C44AEE1F0100000000000000015D0077010000000000002C010000000000D5B101000BCBDF1F0100000000000000015DA0860100000000008038010000000000B1B10100D5CADF1F0100000000000000025DA086010000000000701101000000000005D1AD010091C0D11F0100000000000000005D80EE3600000000004070310000000000809B9E2AA101000000000000";
        var shopEntities = new AionDPS.Aion2.Aion2EntityDirectory();
        new Aion2FrameDecoder(Aion2Protocol.Load(), shopEntities).Decode(Convert.FromHexString(ShopFrame), DateTime.UtcNow).ToList();
        var places = shopEntities.ShopPetsOf(0).ToDictionary(p => p.Slot, p => p.PetId);
        bool shopCards = shopEntities.NewestShopTab?.Tab == 0 && places.Count == 5 && places[5] == 1041 && places[6] == 1108 && places[7] == 1118 && places[8] == 1128 && places[9] == 1161
            && shopEntities.ShopPetsOf(1).Count == 0;
        bool shopClicks = Ui.ShopLayout.TabAt(1465, 104, 3440, 1440) == 0 && Ui.ShopLayout.TabAt(1720, 104, 3440, 1440) == 1 && Ui.ShopLayout.TabAt(1975, 104, 3440, 1440) == 2
            && Ui.ShopLayout.TabAt(1720, 600, 3440, 1440) is null && Ui.ShopLayout.TabAt(2300, 104, 3440, 1440) is null
            && Ui.ShopLayout.OnClose(3388, 55, 3440, 1440) && !Ui.ShopLayout.OnClose(1720, 104, 3440, 1440);
        Console.WriteLine($"  -> shop cards: every pet on its place {shopCards}, clicks on tabs and cross {shopClicks}");

        // the souls of a pet not owned yet: from the login list, counted on; the list of owned pets stays without it until it joins
        shopEntities.SetLocalPetStates(new[] { new Aion2PetState(1108, 1, 18) }, new Dictionary<int, int> { [1041] = 2 });
        shopEntities.NotePetProgress(1041, 1);
        shopEntities.NotePetProgress(1161, 1);
        bool started = shopEntities.LocalPetsStarted[1041] == 3 && shopEntities.LocalPetsStarted[1161] == 1 && shopEntities.LocalPetStates.Count == 1 && Aion2Pets.ProgressNeeded(0) == 5;
        shopEntities.NotePetAdded(1041, 1);
        started &= shopEntities.LocalPetStates.Single(p => p.PetId == 1041) is { Level: 1, Progress: 0 };
        Console.WriteLine($"  -> souls of pets not owned yet are counted: {started}");
        return open && abyss && zones && mapped && points && shopCards && shopClicks && started;
    }
}
