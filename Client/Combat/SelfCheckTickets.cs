using System.IO;
using AionDPS.Aion2;

namespace AionDPS.Combat;

/// <summary>The ticket frames (0x0b61 list, 0x0c61 change): read from real frames of the debug recording of 2026-10-13 (Aahz, login 17:11:54).</summary>
public static class SelfCheckTickets
{
    // the login list of the character Aahz: 73 entries, 492 bytes
    public const string SampleLogin = "0b61490c010000000a0101030000008085800100000000040400000002000600000004070000001c04080000000201090000008085800100000000040a0000000e040b00000002040c00000002010d0000008085800100000000040e0000000e040f0000000e006500000004660000000104670000000101c9000000808580010000000001ca000000808580010000000001cb000000808580010000000001cc000000808580010000000001cd000000808580010000000001ce0000008085800100000000008196980000829698000083969800008496980000859698000086969800008796980000889698000089969800008a969800008b969800008c96980004018793039c0404028793030204038793030804048793030804058793030804068793030304078793032304088793031c04098793030a040a8793030704658793030804c987930307044d8b93030704b18b93030804358f93030704998f930308041d9393030704819393030804059793030704699793030704b59b930302049d9f93030204bda29303070421a3930308048daa93030704f1aa9303080445b693030704a9b6930307042dba9303070415be93030704fdc193030704811d2c04030401b4c4040304814a5d050404824a5d050104834a5d050404844a5d050204854a5d050404864a5d0502";

    public static bool Run()
    {
        Console.WriteLine("[selftest] Tickets (login list, changes, which character they belong to, refills):");
        ServerTime.UseDatesAsServerTimes(); // the dates below are read as the game's own clock
        byte[] list = Convert.FromHexString(SampleLogin);
        bool parsed = Aion2Tickets.TryParseList(list, out List<TicketReading> entries);
        TicketValue odyle = entries.FirstOrDefault(e => e.Id == Aion2Tickets.OdyleId).Value;
        bool listOk = parsed && entries.Count == 73
            && odyle.Count == 540 && odyle.Bonus == 0
            && entries.First(e => e.Id == 7).Value.Count == 28
            && entries.First(e => e.Id == 60000007).Value.Count == 35
            && entries.First(e => e.Id == 3).Value.TimeMs == 25_200_000
            && entries.First(e => e.Id == 1).Value is { Count: 10, Bonus: 1 };
        bool truncated = !Aion2Tickets.TryParseList(list.AsSpan(0, list.Length - 1), out _);
        Console.WriteLine($"  -> login list: {entries.Count} entries, Odyle {odyle.Count}+{odyle.Bonus}, keys 28, boss kills 35, 7 h access time: {listOk}; a frame cut short is refused: {truncated}");

        // changes: Odyle bonus 630 -> 640 with +10 gained (flag 1), and daily 25 with bonus 520 after a use (reason 3)
        bool gain = Aion2Tickets.TryParseUpdate(Convert.FromHexString("0c610108018793038005010a000000"), out TicketReading g, out int reasonG, out int gained)
            && g.Id == Aion2Tickets.OdyleId && g.Value.Bonus == 640 && g.Value.Count == 0 && reasonG == 1 && gained == 10;
        bool used = Aion2Tickets.TryParseUpdate(Convert.FromHexString("0c61000c0187930319880403"), out TicketReading u, out int reasonU, out _)
            && u.Id == Aion2Tickets.OdyleId && u.Value.Count == 25 && u.Value.Bonus == 520 && reasonU == 3;
        bool refill = Aion2Tickets.TryParseUpdate(Convert.FromHexString("0c6100040a0000000e02"), out TicketReading r, out int reasonR, out _) && r.Id == 10 && r.Value.Count == 14 && reasonR == 2;
        Console.WriteLine($"  -> changes: gain with +10={gain}, use={used}, refill={refill}");

        // which character: the login frames between the list and the character record announce the OLD character again
        Aion2Tickets.Reset();
        var t0 = new DateTime(2026, 10, 13, 17, 11, 54);
        Aion2Tickets.NoteCharacter("Chumley", 1304, t0.AddSeconds(-600));
        Aion2Tickets.ReceiveList(entries, t0);
        Aion2Tickets.NoteCharacter("Chumley", 1304, t0.AddSeconds(-600));   // an old announcement in the gap: must not take the list
        bool notYet = Aion2Tickets.Snapshot().Count == 0;
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.OdyleId, new TicketValue(500, 0, 0)), t0.AddSeconds(1)); // waits with the list
        Aion2Tickets.NoteCharacter("Aahz", 1304, t0.AddSeconds(4));          // the character record of the new login
        TicketCharacter? aahz = Aion2Tickets.Snapshot().FirstOrDefault(c => c.Name == "Aahz");
        bool bound = aahz is not null && Aion2Tickets.CurrentName == "Aahz" && aahz.Tickets[Aion2Tickets.OdyleId].Count == 500 && aahz.Tickets[7].Count == 28;
        Aion2Tickets.ReceiveUpdate(new TicketReading(7, new TicketValue(27, 0, 0)), t0.AddSeconds(60));
        bool changed = Aion2Tickets.Snapshot().First(c => c.Name == "Aahz").Tickets[7].Count == 27;
        Console.WriteLine($"  -> old announcement takes nothing={notYet}, list bound to the new character with the change that followed it={bound}, later change applied={changed}");

        // an entry with mask bit 2 (one more u64 after the time) in the list of another player's alt: read to the end instead of refusing the whole list
        bool maskBit2 = Aion2Tickets.TryParseList(Convert.FromHexString("0b61" + "02" + "03" + "03000000" + "8085800100000000" + "80ee360000000000" + "04" + "04000000" + "05"), out List<TicketReading> bit2List)
            && bit2List.Count == 2 && bit2List[0].Id == 3 && bit2List[0].Value.TimeMs == 25_200_000 && bit2List[1].Id == 4 && bit2List[1].Value.Count == 5
            && !Aion2Tickets.TryParseList(Convert.FromHexString("0b61" + "01" + "13" + "03000000" + "8085800100000000"), out _); // bit 16 is still unknown
        // started while a character was already in game: the changes that come (a mission handed in) go to its last saved record, and CurrentName stays empty
        Aion2Tickets.Reset();
        Aion2Tickets.NoteLikelyCharacter("Aahz", 1304);
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.MissionsId, new TicketValue(3, 5, 0)), t0.AddSeconds(100));
        bool startedInGame = Aion2Tickets.CurrentName is null && Aion2Tickets.Snapshot().FirstOrDefault(c => c.Name == "Aahz") is { ServerId: 1304 } started
            && started.Tickets[Aion2Tickets.MissionsId].Count == 3;
        Aion2Tickets.ReceiveList(entries, t0.AddSeconds(200)); // a real login follows: the list belongs to the character the game names, not to the guess
        Aion2Tickets.NoteCharacter("Nunzio", 1304, t0.AddSeconds(204));
        startedInGame = startedInGame && Aion2Tickets.CurrentName == "Nunzio" && Aion2Tickets.Snapshot().First(c => c.Name == "Nunzio").Tickets[7].Count == 28
            && Aion2Tickets.Snapshot().First(c => c.Name == "Aahz").Tickets[Aion2Tickets.MissionsId].Count == 3;
        // a second login of the same character: the purchases of Odyle energy (they come only when the shop is opened) stay, the rest is the new list
        Aion2Tickets.Reset();
        Aion2Tickets.ReceiveList(entries, t0);
        Aion2Tickets.NoteCharacter("Aahz", 1304, t0.AddSeconds(4));
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.ShopOdyleId, new TicketValue(12, 0, 1_900_000_000_000)), t0.AddSeconds(60));
        Aion2Tickets.ReceiveUpdate(new TicketReading(7, new TicketValue(20, 0, 0)), t0.AddSeconds(61));
        Aion2Tickets.ReceiveList(entries, t0.AddSeconds(600)); // the relog
        Aion2Tickets.NoteCharacter("Aahz", 1304, t0.AddSeconds(604));
        TicketCharacter relogged = Aion2Tickets.Snapshot().First(c => c.Name == "Aahz");
        bool relogKeeps = relogged.Tickets[Aion2Tickets.ShopOdyleId] is { Count: 12, TimeMs: 1_900_000_000_000 } && relogged.Tickets[7].Count == 28;
        Console.WriteLine($"  -> an entry with mask bit 2 read={maskBit2}, started in game: changes go to the last saved character={startedInGame}, relog keeps the Odyle purchases and takes the rest from the new list={relogKeeps}");

        // (after Stacy's checks in her fork) the mandatory tasks reset at 09:00 on the German servers' clock all year (08:00 UTC in winter, 07:00 in summer); a count read before it is stale
        static DateTime Utc(int month, int day, int hour, int minute = 0, int second = 0) => new(2026, month, day, hour, minute, second, DateTimeKind.Utc);
        bool missionsReset = Aion2Tickets.LastMissionsReset(Utc(10, 30, 8, 30)).ToUniversalTime() == Utc(10, 30, 8)
            && Aion2Tickets.LastMissionsReset(Utc(10, 30, 7, 59)).ToUniversalTime() == Utc(10, 29, 8)
            && Aion2Tickets.LastMissionsReset(Utc(7, 15, 7, 30)).ToUniversalTime() == Utc(7, 15, 7)
            && Aion2Tickets.LastMissionsReset(Utc(7, 15, 6, 59)).ToUniversalTime() == Utc(7, 14, 7);
        long Ms(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds();
        bool missionsStale = Aion2Tickets.MissionsStale(new TicketValue(5, 5, Ms(Utc(10, 29, 20))), Utc(10, 30, 8, 30))
            && !Aion2Tickets.MissionsStale(new TicketValue(5, 5, Ms(Utc(10, 30, 8, 10))), Utc(10, 30, 8, 30))
            && !Aion2Tickets.MissionsStale(new TicketValue(5, 5, Ms(Utc(10, 29, 20))), Utc(10, 30, 7, 30))
            && Aion2Tickets.MissionsStale(new TicketValue(5, 5, 0), Utc(10, 30, 8, 30));
        // a day's counts: read with the time, the first login after the reset leaves yesterday's head out (the reading stays, stale), a relog the same day keeps the game's
        Aion2Tickets.Reset();
        DateTime day1 = Utc(10, 29, 18);
        Aion2Tickets.ReceiveList(entries, day1);
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.MissionsId, new TicketValue(5, 5, 0)), day1.AddSeconds(1));
        Aion2Tickets.NoteCharacter("Qux", 1304, day1.AddSeconds(4));
        TicketValue evening = Aion2Tickets.Snapshot().First(c => c.Name == "Qux").Tickets[Aion2Tickets.MissionsId];
        bool stamped = evening.Count == 5 && evening.TimeMs == Ms(day1.AddSeconds(1)) && !Aion2Tickets.MissionsStale(evening, day1.AddMinutes(5));
        DateTime login1 = Utc(10, 30, 8, 30);
        Aion2Tickets.ReceiveList(entries, login1);
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.MissionsId, new TicketValue(5, 5, 0)), login1.AddSeconds(1)); // yesterday's, sent again
        Aion2Tickets.NoteCharacter("Qux", 1304, login1.AddSeconds(4));
        TicketValue morning = Aion2Tickets.Snapshot().First(c => c.Name == "Qux").Tickets[Aion2Tickets.MissionsId];
        bool firstLogin = Aion2Tickets.MissionsStale(morning, login1.AddMinutes(1));
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.MissionsId, new TicketValue(2, 3, 0)), login1.AddMinutes(10)); // a hand-in: the game's true count
        DateTime login2 = login1.AddMinutes(30);
        Aion2Tickets.ReceiveList(entries, login2);
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.MissionsId, new TicketValue(2, 3, 0)), login2.AddSeconds(1));
        Aion2Tickets.NoteCharacter("Qux", 1304, login2.AddSeconds(4));
        TicketValue relog = Aion2Tickets.Snapshot().First(c => c.Name == "Qux").Tickets[Aion2Tickets.MissionsId];
        bool sameDay = relog.Count == 2 && !Aion2Tickets.MissionsStale(relog, login2.AddMinutes(1));
        // a character the meter has never seen takes its first head
        Aion2Tickets.ReceiveList(entries, login2.AddMinutes(5));
        Aion2Tickets.ReceiveUpdate(new TicketReading(Aion2Tickets.MissionsId, new TicketValue(4, 4, 0)), login2.AddMinutes(5).AddSeconds(1));
        Aion2Tickets.NoteCharacter("Newbie", 1304, login2.AddMinutes(5).AddSeconds(4));
        bool newcomer = Aion2Tickets.Snapshot().First(c => c.Name == "Newbie").Tickets[Aion2Tickets.MissionsId].Count == 4;
        Console.WriteLine($"  -> missions: reset 09:00 German clock in winter and summer={missionsReset}, stale before it={missionsStale}, read with its time={stamped}, first login of the day leaves yesterday's head out={firstLogin}, relog the same day keeps it={sameDay}, a new character takes it={newcomer}");
        Aion2Tickets.Reset();

        // the limits of the login (recording of 25 December 2026): 5 of 10 requests of the day and 2 of 10 of the week are finished, a hand-in adds one, after the end of the list the count starts again
        byte[] supplyList = Convert.FromHexString("56e2022d6f52000168d9ffaba2010000673526b1a20100000a2d6f520055940f0000000000e42d6f520063940f00000000002d6f520084940f00030000002d6f520088940f00000000002d6f52008b940f00000000002d6f5200af940f00050000002d6f5200bc940f00050000002d6f5200bd940f00080000002d6f5200e2940f0005000000852d6f5200e3940f0000000000356f5200026821b3a1a201000067a5bfc5a20100000a356f520035980f0007000000356f520062980f0000000000356f520081980f0000000000356f52008f980f0000000000356f5200bb980f0000000000356f52000a990f0003000000356f52000d990f0000000000f0356f520010990f0000000000356f520012990f0000000000356f520015990f0000000000");
        bool supplyOk = Aion2Limits.TryParseSupply(supplyList, out List<TicketReading> supply) && supply.Count == 2
            && supply[0].Id == Aion2Limits.SupplyDailyId && supply[0].Value.Count == 5 && supply[1].Id == Aion2Limits.SupplyWeeklyId && supply[1].Value.Count == 2
            && !Aion2Limits.TryParseSupply(supplyList.AsSpan(0, supplyList.Length - 1), out _);
        var limitsAt = new DateTime(2026, 12, 25, 12, 24, 34, DateTimeKind.Utc);
        Aion2Tickets.ReceiveList(entries, limitsAt);
        foreach (TicketReading limit in supply)
        {
            Aion2Tickets.ReceiveUpdate(limit, limitsAt);
        }

        bool arenaOk = Aion2Limits.TryParseArena(Convert.FromHexString("aaff0201"), limitsAt, out TicketReading arenaWin) && arenaWin.Id == Aion2Limits.ArenaId + 1 && arenaWin.Value.Count == 1
            && !Aion2Limits.TryParseArena(Convert.FromHexString("aaff0801"), limitsAt, out _);
        bool dayOk = Aion2Limits.TryParseDay(Convert.FromHexString("a6ff818c000000000000a3e69aa9a2010000"), Aion2Limits.KinahId, out TicketReading kinahDay) && kinahDay.Value.Count == 35_969;
        Aion2Tickets.NoteCharacter("Aahz", 1304, limitsAt.AddSeconds(5));
        int DailyNow() => Aion2Tickets.Snapshot().First(c => c.Name == "Aahz").Tickets[Aion2Limits.SupplyDailyId].Count;
        bool handIn = Aion2Limits.TryParseHandIn(Convert.FromHexString("3ee200002d6f5200bc940f000500000001010000000000000000c2da9925050000000f"), out int handList) && handList == Aion2Limits.SupplyDailyId;
        Aion2Tickets.CountSupply(handList, limitsAt.AddMinutes(1));
        handIn = handIn && DailyNow() == 6;
        Aion2Tickets.CountSupply(handList, limitsAt.AddDays(1));
        handIn = handIn && DailyNow() == 1;
        Console.WriteLine($"  -> limits: supply requests={supplyOk}, arena={arenaOk}, Kinah of the day={dayOk}, a hand-in counts and starts again after the reset={handIn}");
        Aion2Tickets.Reset();

        // refills since the last sight: daily +2 up to 14 (16:00), weekly 35 on Wednesday 16:00
        TicketDef? nightmare = Aion2Tickets.Find(4);
        TicketDef? kills = Aion2Tickets.Find(60000007);
        var seen = new DateTime(2026, 10, 12, 10, 0, 0); // a Monday
        bool refills = nightmare is not null && kills is not null
            && Aion2Tickets.Expected(nightmare, 3, seen, new DateTime(2026, 10, 14, 17, 0, 0)) == 9
            && Aion2Tickets.Expected(nightmare, 13, seen, new DateTime(2026, 10, 14, 17, 0, 0)) == 14
            && Aion2Tickets.Expected(kills, 2, new DateTime(2026, 10, 14, 15, 0, 0), new DateTime(2026, 10, 14, 17, 0, 0)) == 35
            && Aion2Tickets.Expected(kills, 2, new DateTime(2026, 10, 14, 17, 0, 0), new DateTime(2026, 10, 15, 17, 0, 0)) == 2
            && Aion2Tickets.NextReset(kills, new DateTime(2026, 10, 14, 17, 0, 0)) == new DateTime(2026, 10, 21, 16, 0, 0)
            && Aion2Tickets.NextReset(nightmare, new DateTime(2026, 10, 14, 17, 0, 0)) == new DateTime(2026, 10, 15, 16, 0, 0);
        // the daily dungeon: 14 new entries every Wednesday 16:00 game time (09:00 in Central Europe in summer), whatever was left; the extra entries stay behind it
        TicketDef? dungeon = Aion2Tickets.Find(101);
        bool dungeonRefill = dungeon is not null
            && Aion2Tickets.Expected(dungeon, 3, new DateTime(2026, 10, 13, 17, 0, 0), new DateTime(2026, 10, 14, 17, 0, 0)) == 14
            && Aion2Tickets.Expected(dungeon, 5, new DateTime(2026, 10, 7, 17, 0, 0), new DateTime(2026, 10, 14, 15, 0, 0)) == 5
            && Aion2Tickets.Expected(dungeon, 3, new DateTime(2026, 10, 14, 17, 0, 0), new DateTime(2026, 10, 20, 17, 0, 0)) == 3;
        // what the player confirmed: Shugo +2 (3 before Season 2) and Nightmare +2 every day, the Ascension rite 3 every Wednesday, all at 16:00 game time
        TicketDef? shugo = Aion2Tickets.Find(1);
        TicketDef? awaken = Aion2Tickets.Find(80000001);
        bool rules = shugo is not null && awaken is not null && nightmare is not null
            && Aion2Tickets.Expected(shugo, 6, new DateTime(2026, 10, 13, 17, 0, 0), new DateTime(2026, 10, 14, 17, 0, 0)) == 8
            && Aion2Tickets.Expected(shugo, 19, new DateTime(2026, 10, 13, 17, 0, 0), new DateTime(2026, 10, 14, 17, 0, 0)) == 21
            && Aion2Tickets.Expected(nightmare, 1, new DateTime(2026, 10, 13, 17, 0, 0), new DateTime(2026, 10, 14, 17, 0, 0)) == 3
            && Aion2Tickets.Expected(awaken, 1, new DateTime(2026, 10, 13, 17, 0, 0), new DateTime(2026, 10, 14, 17, 0, 0)) == 3
            && Aion2Tickets.Expected(awaken, 1, new DateTime(2026, 10, 14, 17, 0, 0), new DateTime(2026, 10, 20, 17, 0, 0)) == 1;
        // the membership frame: eight effects with one end (31 October 15:18:46 local, 16 days 20 hours left on the recording day)
        string effect = "04000000" + "a9a2aef2a0010000" + "a9c65392a1010000";
        string membershipFrame = "3be3" + "08" + string.Concat(new[] { "22", "23", "25", "26", "27", "28", "29", "2a" }.Select(id => id + effect));
        bool membership = Aion2Tickets.TryParseMembership(Convert.FromHexString(membershipFrame), out TicketReading member)
            && member.Id == Aion2Tickets.PremiumId && member.Value.TimeMs > 1_700_000_000_000;
        var withPremium = new TicketCharacter("Member", 1304, DateTime.UtcNow, new Dictionary<int, TicketValue> { [Aion2Tickets.PremiumId] = member.Value }, 45);
        long endMs = member.Value.TimeMs;
        bool premiumKnown = Aion2Tickets.HasPremium(withPremium, DateTimeOffset.FromUnixTimeMilliseconds(endMs - 1000).UtcDateTime) == true
            && Aion2Tickets.HasPremium(withPremium, DateTimeOffset.FromUnixTimeMilliseconds(endMs + 1000).UtcDateTime) == false
            && Aion2Tickets.HasPremium(new TicketCharacter("Old", 1304, DateTime.UtcNow, new Dictionary<int, TicketValue>()), DateTime.UtcNow) is null
            && !Aion2Tickets.TryParseMembership(Convert.FromHexString("3be30800"), out _);
        bool plainCaps = shugo is not null && Aion2Tickets.Expected(shugo, 11, new DateTime(2026, 10, 13, 17, 0, 0), new DateTime(2026, 10, 14, 17, 0, 0), premium: false) == 12;
        Console.WriteLine($"  -> membership frame read (eight effects, one end)={membership}, premium known / over / unknown={premiumKnown}, caps without it (12 keys)={plainCaps}");
        // the pet auto-loot ticket (entry 44 of the membership frame) and the Daeva passes (frame 0x24e3), real frames of 19 October 2026: Nunzio's login at 16:31
        // (the ticket ran until 17 November 21:45, the game showed 29 d 5 h; the passes 22,720 and 10,190), Skeeve's change at 16:55 (second pass 2,100 / 240)
        const string withTicket = "3be3092204000000a9a2aef2a0010000a9c65392a10100002304000000a9a2aef2a0010000a9c65392a10100002504000000a9a2aef2a0010000a9c65392a10100002604000000a9a2aef2a0010000a9c65392a10100002704000000a9a2aef2a0010000a9c65392a10100002804000000a9a2aef2a0010000a9c65392a10100002904000000a9a2aef2a0010000a9c65392a10100002a04000000a9a2aef2a0010000a9c65392a10100002c0800000083328c50a101000083fa0aeba1010000";
        bool ticketFrame = Aion2Tickets.TryParseMembershipFrame(Convert.FromHexString(withTicket), out List<TicketReading> ticketReadings)
            && ticketReadings.Count == 2
            && ticketReadings.Single(r => r.Id == Aion2Tickets.PremiumId).Value.TimeMs == member.Value.TimeMs
            && Math.Abs(ticketReadings.Single(r => r.Id == Aion2Tickets.AutoLootId).Value.TimeMs - new DateTimeOffset(2026, 11, 17, 21, 45, 0, TimeSpan.FromHours(2)).ToUnixTimeMilliseconds()) < 60_000;
        string benefits = withTicket.Substring(6, 8 * 42);
        bool noTicket = Aion2Tickets.TryParseMembershipFrame(Convert.FromHexString("3be308" + benefits), out List<TicketReading> noTicketReadings)
            && noTicketReadings.Single(r => r.Id == Aion2Tickets.AutoLootId).Value.TimeMs == 0
            && noTicketReadings.Single(r => r.Id == Aion2Tickets.PremiumId).Value.TimeMs == member.Value.TimeMs;
        // a frame with the ticket alone (a ticket was used) leaves the membership alone; an empty list means neither; a broken length is refused
        bool ticketAlone = Aion2Tickets.TryParseMembershipFrame(Convert.FromHexString("3be301" + withTicket.Substring(6 + 8 * 42, 42)), out List<TicketReading> aloneReadings)
            && aloneReadings.Count == 1 && aloneReadings[0].Id == Aion2Tickets.AutoLootId && aloneReadings[0].Value.TimeMs > 1_700_000_000_000
            && Aion2Tickets.TryParseMembershipFrame(Convert.FromHexString("3be300"), out List<TicketReading> emptyReadings) && emptyReadings.Count == 2 && emptyReadings.All(r => r.Value.TimeMs == 0)
            && !Aion2Tickets.TryParseMembershipFrame(Convert.FromHexString("3be30900"), out _);
        bool passFrame = Aion2Tickets.TryParsePass(Convert.FromHexString("24e3023c270000c0580000c05800001efe8754a101000000fff8b9c6ffffff013687010001368701000e0236870100e80a030037870100e80a03000a010000003d270000ce270000ce27000012328854a1010000000776aacafeffff0148a607000148a607000e0248a60700409c000049a60700409c000001000000"), out List<TicketReading> passReadings)
            && passReadings.Count == 2
            && passReadings.Single(r => r.Id == Aion2Tickets.Passes[0].TicketId).Value is { Count: 22720, Bonus: 22720 }
            && passReadings.Single(r => r.Id == Aion2Tickets.Passes[1].TicketId).Value is { Count: 10190, Bonus: 10190 }
            && Aion2Tickets.TryParsePass(Convert.FromHexString("24e3013d27000034080000f00000005f1e0c54a101000000a70a4e02feffff0148a607000148a60700020248a60700409c000049a60700409c00000201000000"), out List<TicketReading> passChange)
            && passChange.Count == 1 && passChange[0].Id == Aion2Tickets.Passes[1].TicketId && passChange[0].Value is { Count: 2100, Bonus: 240 }
            && !Aion2Tickets.TryParsePass(Convert.FromHexString("24e300"), out _);
        // an Asmodian's login (Kijin, 20 October 2026): the passes carry the ids 20044 and 20045 and land on the same two tickets; the name follows the character's side
        bool asmodianPass = Aion2Tickets.TryParsePass(Convert.FromHexString("24e3024c4e00004eb00100e2b80000c9189e4da1010000000e2c918d01000001d60d030001d60d03003e02d60d0300e80a0300d70d0300e80a03000a010000004d4e000072970000983a000047b60548a101000000367c6e2bffffff01e82c090001e82c09003202e82c0900409c0000e92c0900409c000001000000"), out List<TicketReading> asmoReadings)
            && asmoReadings.Count == 2
            && asmoReadings.Single(r => r.Id == Aion2Tickets.Passes[0].TicketId).Value is { Count: 110670, Bonus: 47330 }
            && asmoReadings.Single(r => r.Id == Aion2Tickets.Passes[1].TicketId).Value is { Count: 38770, Bonus: 15000 }
            && Aion2Tickets.Passes[0].NameFor(2321, "de") == "Söldner von Ishalgen" && Aion2Tickets.Passes[0].NameFor(1304, "de") == "Legion der Morgenröte"
            && Aion2Tickets.Passes[1].NameFor(2303, "en") == "Planet's Call" && Aion2Tickets.Passes[1].NameFor(0, "xx") == "Planet's Call";
        // the pass of the event after "Planet's Call" (entry 10047, "Prelude to Flight", weekly limit 15,000) from the login frame of Aahz on 20 November 2026: recognised from the list, with its name and end
        bool eventPass = Aion2Tickets.TryParsePass(Convert.FromHexString("24E3023C270000CAE905009A9200002E0A42F6A1010000804556A7F00000000236870100378701000236870100653787010065023687010090DD05003787010090DD05000A010000003F270000344D0100983A0000AF48FEF0A1010000808D696D2BFFFFFF024AA607004BA60700024AA60700334BA6070033024AA60700084C01004BA60700084C010001000000"), out List<TicketReading> eventReadings)
            && Aion2Tickets.Passes.FirstOrDefault(p => p.FrameId == 10047) is { WeeklyLimit: 15000 } third
            && eventReadings.Single(r => r.Id == third.TicketId).Value is { Count: 85300, Bonus: 15000 }
            && third.NameFor(1304, "de") == "Auftakt zum Höhenflug" && third.End.Year == 2026 && third.End.Month == 12 && Aion2Tickets.PassLevelOf(third.TicketId, 85300) == new Aion2Tickets.PassLevel(51, 300, 5000);
        passFrame = passFrame && eventPass;
        passFrame = passFrame && asmodianPass;
        // the account key of the character list: Elyos (2a 00 00 00 01 02 01) and Asmodian (2c 00 00 00 02 02 01) heads cut from real lists of 19 and 20 October 2026
        static byte[] ListHead(string hex) => Convert.FromHexString(hex).Concat(new byte[40]).ToArray();
        bool accountKeys = AionDPS.Aion2.Protocol.Aion2FrameDecoder.TryReadAccountKey(ListHead("2636000005832200000c24716378566b3155464270662a000000010201"), out string elyosKey) && elyosKey == "$qcxVk1UFBpf"
            && AionDPS.Aion2.Protocol.Aion2FrameDecoder.TryReadAccountKey(ListHead("2636000005832200000c244d57663551596166727a352c000000020201"), out string asmoKey) && asmoKey == "$MWf5QYafrz5"
            && !AionDPS.Aion2.Protocol.Aion2FrameDecoder.TryReadAccountKey(ListHead("2636000005832200000c244d57663551596166727a352c000000030201"), out _)
            && AionDPS.Aion2.Protocol.Aion2FrameDecoder.TryReadAccountKey(ListHead("153600003dfa6c69a10100003dd7da69a101000002410600000c244d57663551596166727a352c000000020201000000"), out string firstLoginKey) && firstLoginKey == "$MWf5QYafrz5"
            && AionDPS.Aion2.Protocol.Aion2SkillNames.FactionOfCode(14) == "Elyos" && AionDPS.Aion2.Protocol.Aion2SkillNames.FactionOfCode(13) == "Elyos" && AionDPS.Aion2.Protocol.Aion2SkillNames.FactionOfCode(15) == "Asmodian"
            && AionDPS.Aion2.Protocol.Aion2SkillNames.FactionOfCode(16) == "Asmodian" && AionDPS.Aion2.Protocol.Aion2SkillNames.FactionOfCode(0) is null;
        passFrame = passFrame && accountKeys;
        // the levels as the game showed them: first pass 15 (1,520 of 1,600), 16 (280), 15 (1,540); 82 (1,300 of 2,300); second pass 15 (460 of 700), 8 (210), 4 (0), 51 (0 of 5,000: after the last level the cost repeats)
        int first = Aion2Tickets.Passes[0].TicketId, second = Aion2Tickets.Passes[1].TicketId;
        bool passLevels = Aion2Tickets.PassLevelOf(first, 22720) == new Aion2Tickets.PassLevel(15, 1520, 1600)
            && Aion2Tickets.PassLevelOf(first, 23080) == new Aion2Tickets.PassLevel(16, 280, 1600)
            && Aion2Tickets.PassLevelOf(first, 22740) == new Aion2Tickets.PassLevel(15, 1540, 1600)
            && Aion2Tickets.PassLevelOf(first, 19110) == new Aion2Tickets.PassLevel(13, 1110, 1600)
            && Aion2Tickets.PassLevelOf(second, 10260) == new Aion2Tickets.PassLevel(15, 460, 700)
            && Aion2Tickets.PassLevelOf(second, 5110) == new Aion2Tickets.PassLevel(8, 210, 700)
            && Aion2Tickets.PassLevelOf(second, 2100) == new Aion2Tickets.PassLevel(4, 0, 700)
            && Aion2Tickets.PassLevelOf(first, 150000) == new Aion2Tickets.PassLevel(82, 1300, 2300) && Aion2Tickets.PassLevelOf(second, 45000) == new Aion2Tickets.PassLevel(51, 0, 5000)
            && Aion2Tickets.PassLevelOf(first, 0) == new Aion2Tickets.PassLevel(1, 0, 1500) && Aion2Tickets.PassLevelOf(12345, 10) is null;
        // the experience of the week belongs to the week it was gained in: a character that was not logged in since the reset has none
        DateTime passNow = DateTime.Now, passReset = ChecklistManual.LastWeeklyReset(passNow);
        TicketValue Gained(DateTime at) => new(20000, 6000, new DateTimeOffset(at).ToUnixTimeMilliseconds());
        passLevels = passLevels && Aion2Tickets.PassWeek(Aion2Tickets.Passes[0], Gained(passReset.AddHours(-1)), passNow) == 0 && Aion2Tickets.PassWeek(Aion2Tickets.Passes[0], Gained(passReset), passNow) == 6000;
        // the warning of the checklist: what the next daily refill brings beyond the cap is lost (Nightmare 14, Shugo 12 / 21 with the membership)
        bool lostTomorrow = shugo is not null && nightmare is not null && dungeon is not null
            && Aion2Tickets.LostAtNextRefill(nightmare, 13, true) == 1 && Aion2Tickets.LostAtNextRefill(nightmare, 14, true) == 2 && Aion2Tickets.LostAtNextRefill(nightmare, 12, true) == 0
            && Aion2Tickets.LostAtNextRefill(shugo, 20, true) == 1 && Aion2Tickets.LostAtNextRefill(shugo, 18, true) == 0 && Aion2Tickets.LostAtNextRefill(shugo, 11, false) == 1
            && Aion2Tickets.LostAtNextRefill(dungeon, 14, true) == 0;
        Console.WriteLine($"  -> pet auto-loot ticket read / none / alone / empty={ticketFrame}/{noTicket}/{ticketAlone}, Daeva pass frames={passFrame}, pass levels={passLevels}, lost at the next refill={lostTomorrow}");
        // game time is Korean time: 16:00 there is 07:00 UTC
        ServerTime.Reset();
        bool korean = ServerTime.FromLocal(new DateTime(2026, 10, 14, 7, 0, 0, DateTimeKind.Utc)) == new DateTime(2026, 10, 14, 16, 0, 0)
            && ServerTime.ToLocal(new DateTime(2026, 10, 14, 16, 0, 0)).ToUniversalTime() == new DateTime(2026, 10, 14, 7, 0, 0, DateTimeKind.Utc);
        ServerTime.UseDatesAsServerTimes();
        // the free entries of a weekly ticket are lost at the Wednesday refill (the warning runs from Tuesday on), the extra tickets stay; a daily ticket has no such warning
        bool weeklyWarn = awaken is not null && nightmare is not null
            && Aion2Tickets.FreeLostAtWeeklyReset(awaken, 3, new DateTime(2026, 12, 1, 0, 30, 0)) == 3
            && Aion2Tickets.FreeLostAtWeeklyReset(awaken, 2, new DateTime(2026, 12, 2, 15, 0, 0)) == 2
            && Aion2Tickets.FreeLostAtWeeklyReset(awaken, 3, new DateTime(2026, 11, 30, 23, 0, 0)) == 0
            && Aion2Tickets.FreeLostAtWeeklyReset(awaken, 0, new DateTime(2026, 12, 1, 12, 0, 0)) == 0
            && Aion2Tickets.FreeLostAtWeeklyReset(awaken, 3, new DateTime(2026, 12, 2, 17, 0, 0)) == 0
            && Aion2Tickets.FreeLostAtWeeklyReset(nightmare, 14, new DateTime(2026, 12, 1, 12, 0, 0)) == 0;
        // every row reads the same way: used / maximum with the extra tickets apart; tickets give what is left, the other counters what is done
        Ui.ChecklistRow Ticket(int left, int cap, int extra, bool locked = false) => new("t", Ui.ChecklistGroup.Overview, "t", left, cap, false, false, extra, null, null, locked);
        Ui.ChecklistRow Done(int done, int cap) => new("d", Ui.ChecklistGroup.Daily, "d", done, cap, false, true);
        bool rowReading = Ticket(3, 3, 0) is { Used: 0, FreeLeft: 3, Extra: 0, State: Ui.ChecklistState.Open }
            && Ticket(0, 3, 4) is { Used: 3, FreeLeft: 0, Extra: 4, State: Ui.ChecklistState.ExtraOnly }
            && Ticket(0, 3, 0) is { Used: 3, State: Ui.ChecklistState.Done }
            && Ticket(2, 14, 3) is { Used: 12, FreeLeft: 2, State: Ui.ChecklistState.Open }
            && Ticket(0, 3, 4, locked: true) is { Used: 0, Extra: 0, State: Ui.ChecklistState.Locked }
            && Done(0, 1) is { Used: 0, FreeLeft: 1, State: Ui.ChecklistState.Open } && Done(1, 1).State == Ui.ChecklistState.Done && Done(3, 5) is { Used: 3, FreeLeft: 2 };
        Console.WriteLine($"  -> weekly free entries lost from Tuesday on, extras stay={weeklyWarn}, one reading for every row (used / maximum, extras apart)={rowReading}");
        Console.WriteLine($"  -> Shugo +3 / Nightmare +2 daily and Ascension 3 on Wednesdays={rules}, daily dungeon back to 14 every Wednesday 16:00 game time={dungeonRefill}, game time is Korean time (16:00 there = 07:00 UTC)={korean}");
        Console.WriteLine($"  -> refills (daily +2 up to the cap, weekly set on Wednesday 16:00): {refills}; the table has {Aion2Tickets.Catalog.Count} tickets, German name of Odyle energy: {Aion2Tickets.Find(Aion2Tickets.OdyleId)?.NameIn("de")}");

        // the cooldown list 0x4738 (17:26:37, Aahz): 25 entries, Fury-type skill 11,250,000 with 109,500 left, the dodge 11,000,100 ready, 11,190,000 with 10,450
        const string cooldowns = "4738196041ae00004d0400000077230000004e040000007cc54a000050a9ab00bcd70624d9a700000075a80000f0beaa00d251605fa90000801eac0000e008ad0090f40430ccad00e0c10140f3ad00e6a0039045ac0000a06cac0000808fae0000d070aa0000d0ffa70000f04da80000e026a8000000e6aa000020c3a80000109ca800000057ad0000";
        byte[] cd = Convert.FromHexString(cooldowns);
        bool cdParsed = Aion2Cooldowns.TryParse(cd, out List<CooldownEntry> cdEntries);
        bool cooldownOk = cdParsed && cdEntries.Count == 25
            && cdEntries.First(e => e.Id == 11250000).Remaining == 109500
            && cdEntries.First(e => e.Id == 11000100).Remaining == 0
            && cdEntries.First(e => e.Id == 11190000).Remaining == 10450
            && !Aion2Cooldowns.TryParse(cd.AsSpan(0, cd.Length - 1), out _);
        Aion2Cooldowns.Reset();
        Aion2Cooldowns.Receive(cdEntries, t0);
        Aion2Cooldowns.Receive(new List<CooldownEntry> { new(11100000, 40600) }, t0.AddSeconds(2));   // a short frame names one skill; the rest stays
        (IReadOnlyList<CooldownEntry> kept, _) = Aion2Cooldowns.Last;
        bool shortKeeps = kept.Count == 25 && kept.First(e => e.Id == 11100000).Remaining == 40600 && kept.First(e => e.Id == 11250000).Remaining == 109500;
        Aion2Cooldowns.Reset();
        Console.WriteLine($"  -> cooldown list 0x4738: 25 entries and the numbers read={cooldownOk}, a short frame changes only its skill={shortKeeps}");

        // the speed of a skill's own counter, from real numbers of the recording of 2026-10-29 (Aahz, skill 11,300,000: 36,850 at the use, then every 0.6 to 1 s) - about 2,200 a second, not the assumed 2,400
        Aion2Cooldowns.Reset();
        var u0 = new DateTime(2026, 10, 29, 17, 20, 0);
        (double Offset, int Value)[] series = { (0.0, 36850), (1.051, 34800), (1.602, 33250), (2.652, 31200), (3.301, 29550), (3.999, 27850), (4.75, 26100) };
        Aion2Cooldowns.Receive(new List<CooldownEntry> { new(11300000, series[0].Value) }, u0);
        bool rateNotYet = Aion2Cooldowns.MeasuredRate(11300000) is null && !Aion2Cooldowns.Left(11300000, series[0].Value, u0, u0).Measured;
        foreach ((double offset, int value) in series.Skip(1))
        {
            Aion2Cooldowns.Receive(new List<CooldownEntry> { new(11300000, value) }, u0.AddSeconds(offset));
        }

        double? measured = Aion2Cooldowns.MeasuredRate(11300000);
        (double leftSeconds, _, bool isMeasured) = Aion2Cooldowns.Left(11300000, 26100, u0.AddSeconds(4.75), u0.AddSeconds(4.75));
        bool rateOk = measured is > 2100 and < 2300 && isMeasured && Math.Abs(leftSeconds - 26100 / measured!.Value) < 0.001;
        // a stone takes 10 s of the counter off at once (a jump): the speed is that of the numbers after it
        Aion2Cooldowns.Receive(new List<CooldownEntry> { new(11300000, 16000) }, u0.AddSeconds(5.35));
        Aion2Cooldowns.Receive(new List<CooldownEntry> { new(11300000, 14600) }, u0.AddSeconds(6.0));
        Aion2Cooldowns.Receive(new List<CooldownEntry> { new(11300000, 13100) }, u0.AddSeconds(6.6));
        double? afterJump = Aion2Cooldowns.MeasuredRate(11300000);
        bool jumpOk = afterJump is > 2000 and < 2600;
        // used again: the counter starts over and the old speed is forgotten
        Aion2Cooldowns.Receive(new List<CooldownEntry> { new(11300000, 40000) }, u0.AddSeconds(60));
        bool restartOk = Aion2Cooldowns.MeasuredRate(11300000) is null;
        Aion2Cooldowns.Reset();
        Console.WriteLine($"  -> cooldown speed per skill: not before two numbers={rateNotYet}, measured {measured:F0} a second from the recording={rateOk}, after a jump of the counter={jumpOk}, used again starts over={restartOk}");

        // the hand-ticked part: count of the five daily tasks (cleared at 16:00) and the weekly scroll counters (cleared Wednesday 16:00)
        string tmp = Path.Combine(Path.GetTempPath(), $"checklist-{Guid.NewGuid():N}.json");
        ChecklistManual.PathOverride = tmp;
        ChecklistManual.Reset();
        var wed = new DateTime(2026, 10, 14, 17, 0, 0); // a Wednesday after the reset
        ChecklistManual.Step("Aahz", ChecklistManual.Counter.Verteron, 5, wed);
        ChecklistManual.Step("Aahz", ChecklistManual.Counter.Verteron, 10, wed);   // stops at 12
        ChecklistManual.Step("Aahz", ChecklistManual.Counter.Abyss, 3, wed);
        ChecklistManual.Step("Aahz", ChecklistManual.Counter.Abyss, -9, wed);  // stops at 0
        ChecklistManual.State same = ChecklistManual.Get("Aahz", wed.AddHours(1));
        bool ticks = same.Verteron == 12 && same.Abyss == 0;
        ChecklistManual.Reset(); // read back from the file
        ChecklistManual.State next = ChecklistManual.Get("Aahz", new DateTime(2026, 10, 15, 15, 0, 0)); // Thursday 15:00: before the 16:00 of the day, after Wednesday's
        bool keptUntilReset = next.Verteron == 12;          // daily: the reset of Thursday 16:00 has not come yet
        ChecklistManual.State daily = ChecklistManual.Get("Aahz", new DateTime(2026, 10, 15, 16, 1, 0));
        bool dailyCleared = daily.Verteron == 12; // the weekly counter stays
        ChecklistManual.State weekly = ChecklistManual.Get("Aahz", new DateTime(2026, 10, 21, 16, 1, 0));
        bool weeklyCleared = weekly.Verteron == 0 && weekly.Abyss == 0;
        bool resetTimes = ChecklistManual.LastDailyReset(new DateTime(2026, 10, 14, 15, 59, 0)) == new DateTime(2026, 10, 13, 16, 0, 0)
            && ChecklistManual.LastWeeklyReset(new DateTime(2026, 10, 14, 15, 59, 0)) == new DateTime(2026, 10, 7, 16, 0, 0)
            && ChecklistManual.LastWeeklyReset(new DateTime(2026, 10, 14, 16, 0, 0)) == new DateTime(2026, 10, 14, 16, 0, 0);
        var thu = new DateTime(2026, 11, 19, 21, 48, 0); // Thursday after the reset of 21:30
        ChecklistManual.NoteCorridorEntry("Aahz", 503001, thu);
        ChecklistManual.NoteCorridorEntry("Aahz", 503001, thu.AddMinutes(3)); // the same corridor again counts once
        ChecklistManual.NoteCorridorEntry("Aahz", 503002, thu.AddMinutes(10));
        ChecklistManual.Reset();
        bool corridorKept = ChecklistManual.CorridorEntered("Aahz", 503001, thu.AddHours(1)) && ChecklistManual.CorridorEntered("Aahz", 503002, thu.AddHours(1))
            && !ChecklistManual.CorridorEntered("Aahz", 503003, thu.AddHours(1))
            && !ChecklistManual.CorridorEntered("Nunzio", 503001, thu.AddHours(1))
            && !ChecklistManual.CorridorEntered("Aahz", 503001, new DateTime(2026, 11, 21, 21, 31, 0))  // Saturday 21:30 reset
            && ChecklistManual.LastCorridorReset(new DateTime(2026, 11, 21, 21, 29, 0)) == new DateTime(2026, 11, 19, 21, 30, 0)
            && ChecklistManual.LastCorridorReset(new DateTime(2026, 11, 20, 12, 0, 0)) == new DateTime(2026, 11, 19, 21, 30, 0)
            && Aion2.Protocol.Aion2Zones.IsAbyssCorridor(503002) && !Aion2.Protocol.Aion2Zones.IsAbyssCorridor(20);
        // the game's usage time of a corridor: full = open and unused (nothing entered), part used = entered, 0 after the full time = used up, 0 alone = nothing known
        ChecklistManual.NoteCorridorTime("Aahz", 10000001, 0, thu.AddHours(2));
        ChecklistManual.NoteCorridorTime("Aahz", 10000001, 130000, thu.AddHours(2));
        bool openNotEntered = !ChecklistManual.CorridorEntered("Aahz", 503003, thu.AddHours(2)) && ChecklistManual.CorridorGranted("Aahz", 503003, thu.AddHours(2));
        ChecklistManual.NoteCorridorTime("Aahz", 10000001, 0, thu.AddHours(2).AddMinutes(5));
        bool usedUp = ChecklistManual.CorridorEntered("Aahz", 503003, thu.AddHours(2).AddMinutes(5));
        ChecklistManual.NoteCorridorTime("Nunzio", 10000002, 0, thu.AddHours(2));
        bool zeroAlone = !ChecklistManual.CorridorEntered("Nunzio", 503001, thu.AddHours(2));
        ChecklistManual.NoteCorridorTime("Nunzio", 10000003, 40000, thu.AddHours(2));
        bool partUsed = ChecklistManual.CorridorEntered("Nunzio", 503002, thu.AddHours(2));
        ChecklistManual.NoteCorridorTime("Nunzio", 10000001, 0, thu.AddHours(2), atJoin: true);
        bool closedAtJoin = ChecklistManual.CorridorClosed("Nunzio", 503003, thu.AddHours(2)) && !ChecklistManual.CorridorClosed("Nunzio", 503003, new DateTime(2026, 11, 21, 21, 31, 0));
        // the holders of the artifacts (a frame from the recording of 20 November: 1001 held by side 2, 1002 and 1003 by side 1) and a corridor that was open (full time) = our side is 1, so the Roots of Reshanta are closed
        bool ownersRead = Aion2Tickets.TryParseAbyssOwners(Convert.FromHexString("05e301e9030000030190667af5a1010000c0e1baffa101000003e9030000f1c81000020000000000000000ea030000f3c81000010000000000000000eb030000f5c81000010000000000000000"), out var owners)
            && owners.Count == 3 && owners[0] == (1001, 2) && owners[1] == (1002, 1);
        ChecklistManual.NoteCorridorTime("Chumley", 10000002, 130000, thu.AddHours(3));
        ChecklistManual.NoteCorridorOwners("Chumley", owners, new Dictionary<int, long>(), thu.AddHours(3));
        bool ownerClosed = ChecklistManual.CorridorClosed("Chumley", 503003, thu.AddHours(3)) && !ChecklistManual.CorridorClosed("Chumley", 503001, thu.AddHours(3)) && !ChecklistManual.CorridorClosed("Chumley", 503002, thu.AddHours(3));
        // the entrance from the safe zone (18 December): one visit id (504013) for every corridor counts as an entry into the corridor of the own side
        ChecklistManual.NoteCorridorEntry("Skeeve", 504013, thu.AddHours(3)); ChecklistManual.NoteCorridorEntry("Nunzio", 504014, thu.AddHours(3));
        bool safeZoneEntry = ChecklistManual.CorridorEntered("Skeeve", 503001, thu.AddHours(3)) && Aion2.Protocol.Aion2Zones.IsAbyssCorridor(504013);
        corridorKept = corridorKept && safeZoneEntry && ownersRead && ownerClosed && closedAtJoin && openNotEntered && usedUp && zeroAlone && partUsed;
        Console.WriteLine($"  -> abyss corridor entries per character, kept after reload={corridorKept}");
        // the scroll merchants of the Middle Abyss (30 December 2026): the scroll of the own base (5 a week) and the Battlescar scroll (2 a week), each in its own row; a purchase adds up, the opened shop replaces
        DateTime week = thu.AddHours(4);
        ChecklistManual.NoteGoods(new[] { (141019901u, 3), (141019902u, 1) }, week, true);
        ChecklistManual.NoteGoods(new[] { (141019901u, 1) }, week, true);
        ChecklistManual.State scrolls = ChecklistManual.Get(ChecklistManual.SharedKey, week);
        bool middleScrolls = ChecklistManual.MiddleCount(scrolls) == 4 && ChecklistManual.MiddleScarCount(scrolls) == 1 && ChecklistManual.MiddleFromEast(scrolls) && ChecklistManual.OuterCount(scrolls) == 0;
        ChecklistManual.NoteGoods(new[] { (141019901u, 5), (141019902u, 2) }, week, false);
        scrolls = ChecklistManual.Get(ChecklistManual.SharedKey, week);
        middleScrolls &= ChecklistManual.MiddleCount(scrolls) == 5 && ChecklistManual.MiddleScarCount(scrolls) == 2;
        Console.WriteLine($"  -> scrolls of the Middle Abyss counted from the shop: {middleScrolls}");
        corridorKept &= middleScrolls;
        ChecklistManual.PathOverride = null;
        ChecklistManual.Reset();
        try { File.Delete(tmp); } catch (IOException) { }
        Console.WriteLine($"  -> hand-ticked part: ticks and counters (stop at 12 and 0)={ticks}, kept until 16:00={keptUntilReset}, daily cleared and weekly kept={dailyCleared}, weekly cleared next Wednesday={weeklyCleared}, reset times={resetTimes}");

        // the quest list 0x1c8d: taken and handed-in missions of the day (head of the frame at 16:21:00 on 14 October: 3 taken in the list head, 5 handed in; on 17 October the first number reached 6 with only five missions accepted)
        bool missionsRead = Aion2Tickets.TryParseMissions(Convert.FromHexString("1c8d030000000500000011150200"), out TicketReading missions)
            && missions.Id == Aion2Tickets.MissionsId && missions.Value.Count == 5 && missions.Value.Bonus == 3
            && !Aion2Tickets.TryParseMissions(Convert.FromHexString("1c8d150000000500000011150200"), out _)
            && Aion2Tickets.TryParseMissions(Convert.FromHexString("1c8d060000000500000013850200"), out TicketReading sixTaken)
            && sixTaken.Value.Count == 5 && sixTaken.Value.Bonus == 6
            && !Aion2Tickets.TryParseMissions(Convert.FromHexString("1c8d0300"), out _);
        Console.WriteLine($"  -> mission counter from the quest list 0x1c8d: {missionsRead}");

        // the shop counters 0x8e56 (12:38:27 on 14 October: the 20th purchase of Odyle energy; counter 100100 = another item, not read)
        // 18 November: 1209 = 4 (per character) and 1210 = 16 (per server) after the 20 purchases; 1172 (soul crystals) is not read
        bool shopRead = Aion2Tickets.TryParseShopCounters(Convert.FromHexString("8e560000" + "03" + "94040000e8030000800d8111a2010000" + "b904000004000000800d8111a2010000" + "ba04000010000000800d8111a2010000"), out var shop)
            && shop.Count == 2 && shop[0].Id == Aion2Tickets.ShopOdyleId && shop[0].Value.Count == 4 && shop[1].Id == Aion2Tickets.ShopOdyleServerId && shop[1].Value.Count == 16 && shop[1].Value.TimeMs == 1795590000000
            && !Aion2Tickets.TryParseShopCounters(Convert.FromHexString("8e560000"), out _);
        Console.WriteLine($"  -> shop counter of the Odyle purchase 0x8e56: {shopRead}");

        // the conversion counters 0x8f8d (login: 1 + 1 entries here) and 0x8b8d (after a conversion)
        byte[] conv = Convert.FromHexString("8f8d0000" + "0000" + "02" + "3117da0104000000" + "3217da0100000000" + "01" + "3217da0102000000");
        // after a conversion the game sends the entry of the recipe converted: 31070001 brings the count per server, 31070002 the one per character (each frame one reading)
        byte[] convChange = Convert.FromHexString("8b8d0000" + "01" + "3117da01" + new string('0', 52) + "0600000003000000");
        byte[] convChangeCharacter = Convert.FromHexString("8b8d0000" + "01" + "3217da01" + new string('0', 52) + "0600000003000000");
        bool convRead = Aion2Tickets.TryParseConversionCounters(conv, new DateTime(2026, 11, 18, 17, 0, 0), out var convTickets)
            && convTickets.Count == 2 && convTickets[0].Id == Aion2Tickets.ConvertServerId && convTickets[0].Value.Count == 4 && convTickets[1].Id == Aion2Tickets.ConvertCharacterId && convTickets[1].Value.Count == 2
            && Aion2Tickets.TryParseConversionCounters(convChange, new DateTime(2026, 11, 18, 17, 0, 0), out var convNew) && convNew.Count == 1 && convNew[0].Id == Aion2Tickets.ConvertServerId && convNew[0].Value.Count == 6
            && Aion2Tickets.TryParseConversionCounters(convChangeCharacter, new DateTime(2026, 11, 18, 17, 0, 0), out var convNewCharacter) && convNewCharacter.Count == 1 && convNewCharacter[0].Id == Aion2Tickets.ConvertCharacterId && convNewCharacter[0].Value.Count == 3
            && !Aion2Tickets.TryParseConversionCounters(conv.AsSpan(0, conv.Length - 1), new DateTime(2026, 11, 18, 17, 0, 0), out _);
        Console.WriteLine($"  -> conversion counters 0x8f8d / 0x8b8d: {convRead}");

        // the target power widget (after Stacy's fork): green below 95 %, red above 105 %, yellow within; unknown own power = no colour
        bool targetSide = AionDPS.Ui.TargetPowerView.Side(0.9) == -1 && AionDPS.Ui.TargetPowerView.Side(1.2) == 1 && AionDPS.Ui.TargetPowerView.Side(1.04) == 0
            && AionDPS.Ui.TargetPowerView.Side(0.96) == 0 && AionDPS.Ui.TargetPowerView.Side(null) == 0;
        Console.WriteLine($"  -> target power colour bands: {targetSide}");

        // the purchase counters of shop goods (18 November: 12 Verteron scrolls bought in one go, then the shop opened again)
        bool goodsRead = Aion2Tickets.TryParseGoodsCounters(Convert.FromHexString("038c00065983000001fdb8ed070c000000"), out var bought)
            && bought.Count == 1 && bought[0] == (133019901u, 12)
            && Aion2Tickets.TryParseGoodsCounters(Convert.FromHexString("018c0000aab40201fdb8ed070c000000122631efa1010000"), out var opened) && opened.Count == 1 && opened[0] == (133019901u, 12)
            && !Aion2Tickets.TryParseGoodsCounters(Convert.FromHexString("018c0000bee4010023127ceaa1010000"), out _);
        Console.WriteLine($"  -> shop goods counters 0x038c / 0x018c: {goodsRead}");

        // the level a counter needs: below it the checklist greys it out (unknown level = unlocked)
        var low = new TicketCharacter("Low", 1304, DateTime.UtcNow, new Dictionary<int, TicketValue>(), 28);
        var high = low with { Level = 45 };
        var unknown = low with { Level = 0 };
        bool locks = Aion2Tickets.IsLocked(low, 101) && Aion2Tickets.IsLocked(low, 4) && Aion2Tickets.IsLocked(low, 80000001) && Aion2Tickets.IsLocked(low, 8)
            && !Aion2Tickets.IsLocked(low, Aion2Tickets.OdyleId) && !Aion2Tickets.IsLocked(low, 1) && !Aion2Tickets.IsLocked(high, 4) && !Aion2Tickets.IsLocked(unknown, 4)
            && Aion2Tickets.IsLocked(high with { CombatPower = 49_999, ItemLevel = 3000 }, 80000001) && !Aion2Tickets.IsLocked(high with { CombatPower = 60_004, ItemLevel = 852 }, 80000001)
            && Aion2Tickets.UnlockLevel(101) == 30 && Aion2Tickets.UnlockLevel(Aion2Tickets.OdyleId) == 22;
        Console.WriteLine($"  -> counters locked by level (daily dungeon 30, Nightmare/Ascension/Invasion 45, Odyle 22, Shugo 13)={locks}");

        // the character list of the login (0x2636): every character of the account with its basics, cut out of the real list of 19 October 2026 (two of the four
        // characters of one account; the game showed Aahz at level 45 with item level 2,661 and Skeeve at level 22 with 318)
        string zeros = new('0', 160);
        List<AccountCharacter> account = AccountCharacterList.Parse(Convert.FromHexString("26360000" + "00000000ca080000044161687a0600000001022d00000000000000650a0000000000000000000001000000000000000000000008416b617473756b695eea9254a1010000ea917b47bac1964600b6f546f8070000e1b5a9f2a0010000" + zeros + "353b03000000180500000000f649824fa10100002cd8cc0100000000" + "00000000c70e000006536b656576651a000000010216000000000000003e01000025140c000000000001000000000000000000000008416b617473756b69c8351a54a1010000d910b3c60ff23047009065462908000019460e06a1010000" + zeros + "d6c303000000180500000000f649824fa1010000b4d2cc0100000000"));
        bool listRead = account.Count == 2
            && account[0] is { Name: "Aahz", ClassCode: 6, Faction: 1, Level: 45, ItemLevel: 2661, Legion: "Akatsuki", ServerId: 1304, CharacterId: 211765, LastOnlineMs: 1792420276830, CreatedMs: 1790777603553 }
            && account[1] is { Name: "Skeeve", ClassCode: 26, Faction: 1, Level: 22, ItemLevel: 318, Legion: "Akatsuki", ServerId: 1304, CharacterId: 246742, LastOnlineMs: 1792412366280, CreatedMs: 1791102961177 }
            && AccountCharacterList.Parse(Convert.FromHexString("26360000000000")).Count == 0;
        // the list gives every character of the account an entry in the checklist (without counters); a deleted one goes again (also one with counters),
        // a login keeps what the list told
        Aion2Tickets.Reset();
        Aion2Tickets.NoteListedCharacters("acct", account);
        IReadOnlyList<TicketCharacter> listed = Aion2Tickets.Snapshot();
        bool listedEntries = listed.Count == 2 && listed.All(c => c.Tickets.Count == 0 && c.Account == "acct") && listed.Single(c => c.Name == "Skeeve").ItemLevel == 318;
        Aion2Tickets.NoteListedCharacters("acct", new[] { account[0] });
        bool deletedGone = Aion2Tickets.Snapshot().Count == 1 && Aion2Tickets.Snapshot()[0].Name == "Aahz";
        DateTime loginAt = new(2026, 10, 19, 17, 0, 0, DateTimeKind.Utc);
        Aion2Tickets.ReceiveList(new[] { new TicketReading(Aion2Tickets.PremiumId, new TicketValue(0, 0, 1_800_000_000_000)) }, loginAt);
        Aion2Tickets.NoteCharacter("Aahz", 1304, loginAt.AddSeconds(4), 45);
        TicketCharacter loggedIn = Aion2Tickets.Snapshot().Single(c => c.Name == "Aahz");
        bool listKept = loggedIn.Tickets.Count == 1 && loggedIn.ClassCode == 6 && loggedIn.ItemLevel == 2661;
        Aion2Tickets.NoteListedCharacters("acct", new[] { account[1] }); // Aahz has counters but this list lacks him: he is deleted
        listKept = listKept && Aion2Tickets.Snapshot().Select(c => c.Name).SequenceEqual(new[] { "Skeeve" });
        Console.WriteLine($"  -> character list read (two real entries: class, level, item level, legion, times, server, character id)={listRead}, entries for characters without counters={listedEntries}, deleted one goes={deletedGone}, login keeps the list's basics={listKept}");
        // what the server answers for another character (GET /api/players/:id, shaped like the real answer for Namì): the profile and NC's character view are read together
        const string serverAnswer = """
            {"player":{"id":119,"slug":"namitio-kaisinel","name":"Namì","guild":"Akatsuki","faction":"Elyos","serverId":4,"serverName":"Europe - Kaisinel"},
             "character":{"attributes":{"main":[{"id":1,"key":"str","value":39}],"lords":[{"id":7,"key":"justice","value":62}]},"wing":{"id":30200101},"wingSkin":{"id":30500101},
                          "activePet":{"id":1192,"level":2},"combatPower":116565,"itemLevel":2400},
             "profile":{"level":45,"className":"Cleric","averageItemLevel":70.1,"updatedAt":"2026-10-19 17:36:05","titles":[{"slot":1,"titleId":13010021}],
                        "skills":[{"id":17290000,"level":20,"baseLevel":20,"stigma":true,"equipped":false,"stones":null},{"id":11010000,"level":5,"baseLevel":5,"stigma":false,"equipped":true,"stones":[1,2]}],
                        "species":[{"id":2,"level":10,"progress":0,"effects":[{"page":1,"slot":0,"stat":19,"value":15,"kind":5}]}],"pets":[{"species":2,"level":10,"kinds":[5,1,2]}],
                        "daevanion":[{"board":71,"activePoints":113},{"board":72,"activePoints":20}],
                        "gear":[{"slot":1,"itemId":110730047,"enchant":15,"stones":[{"stat":104,"tier":2},{"stat":317,"tier":3}],"stats":[{"stat":282,"value":1220}],"godstone":{"itemId":19950004,"name":"Theostone"},
                                 "skillBonuses":[{"skill":11170000,"level":1}]},{"slot":3,"itemId":210330052}]}}
            """;
        using System.Text.Json.JsonDocument answer = System.Text.Json.JsonDocument.Parse(serverAnswer);
        AionDPS.Upload.RemoteCharacter? remote = AionDPS.Upload.RemoteCharacterClient.Parse(answer.RootElement);
        using System.Text.Json.JsonDocument bare = System.Text.Json.JsonDocument.Parse("{\"player\":{\"name\":\"Heimdall\"},\"character\":{\"itemLevel\":40}}");
        AionDPS.Upload.RemoteCharacter? bareRemote = AionDPS.Upload.RemoteCharacterClient.Parse(bare.RootElement);
        using System.Text.Json.JsonDocument nothing = System.Text.Json.JsonDocument.Parse("{\"error\":\"player_not_found\"}");
        bool remoteRead = remote is { Name: "Namì", Level: 45, ClassName: "Cleric", Faction: "Elyos", Guild: "Akatsuki", ItemLevel: 2400, CombatPower: 116565, WingId: 30200101, WingSkinId: 30500101, ActivePetId: 1192, ActivePetLevel: 2 }
            && Math.Abs(remote.AverageItemLevel - 70.1) < 0.001 && remote.Gear.Count == 2 && remote.Titles.Count == 1 && remote.Titles[0].TitleId == 13010021
            && remote.Gear[0] is { SlotIndex: 1, ItemId: 110730047, Enchant: 15, GodstoneId: 19950004 } weapon && weapon.Stones!.Count == 2 && weapon.Stones[1].StatId == 317 && weapon.Stones[1].Tier == 3
            && weapon.Stats![0].StatId == 282 && weapon.Stats[0].Value == 1220 && weapon.SkillBonuses![0].SkillId == 11170000
            && remote.Gear[1] is { SlotIndex: 3, Enchant: 0, GodstoneId: 0 }
            && remote.Attributes is { } values && values[1] == 39 && values[7] == 62
            && remote.Slug == "namitio-kaisinel" && remote.Skills!.Count == 2 && remote.Skills[0] is { SkillId: 17290000, Level: 20, Stigma: true, Equipped: false, Stones: null }
            && remote.Skills[1] is { SkillId: 11010000, Equipped: true } && remote.Skills[1].Stones!.SequenceEqual(new[] { 1, 2 })
            && remote.Species![0] is { SpeciesId: 2, Level: 10 } && remote.Species[0].Effects[0] is { Page: 1, Slot: 0, StatId: 19, Value: 15, Kind: 5 }
            && remote.Pets![0] is { SpeciesId: 2, Level: 10 } && remote.Pets[0].Kinds.SequenceEqual(new[] { 5, 1, 2 }) && remote.DaevanionPoints == 133
            && bareRemote is { Name: "Heimdall", ItemLevel: 40, Attributes: null } && bareRemote.Gear.Count == 0
            && AionDPS.Upload.RemoteCharacterClient.Parse(nothing.RootElement) is null;
        Console.WriteLine($"  -> the server's answer for another character read (equipment with stones and god stone, attributes, wings, pet, titles; a character without a profile; no player)={remoteRead}");
        // the Odyle energy: 15 every three hours in step with 16:00, also overnight and offline, never over the cap; the numbers of the login of 24 December 2026 (0 at 20:06, 60 at 09:44, here on the server's clock)
        var out1 = new DateTime(2026, 12, 24, 4, 6, 0);
        bool odyleRefill = Aion2Tickets.NextOdyleRefill(out1) == new DateTime(2026, 12, 24, 7, 0, 0) && Aion2Tickets.NextOdyleRefill(new DateTime(2026, 12, 24, 22, 0, 0)) == new DateTime(2026, 12, 25, 1, 0, 0)
            && Aion2Tickets.NextOdyleRefill(new DateTime(2026, 12, 24, 15, 59, 0)).Hour == 16
            && Aion2Tickets.ExpectedOdyle(15, out1, new DateTime(2026, 12, 24, 17, 44, 0), 840) == 75 && Aion2Tickets.ExpectedOdyle(15, out1, out1.AddHours(2), 840) == 15
            && Aion2Tickets.ExpectedOdyle(830, out1, out1.AddDays(9), 840) == 840 && Aion2Tickets.ExpectedOdyle(900, out1, out1.AddDays(9), 840) == 900;
        // what lies in items: the own stacks and the newest reading of the account storage, without what ran out
        long nowMs = new DateTimeOffset(out1, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var stocks = new Dictionary<string, Aion2OdyleItems.Reading>
        {
            ["Aahz"] = new(new() { new(400, 0, false), new(40, nowMs - 1, false), new(80, nowMs + 1000, true) }, out1.AddDays(-1)),
            ["Skeeve"] = new(new() { new(10, 0, false), new(120, 0, true) }, out1),
        };
        bool odyleItems = Aion2OdyleItems.Energy(stocks, "Aahz", out1) == 520 && Aion2OdyleItems.Energy(stocks, "Skeeve", out1) == 130 && Aion2OdyleItems.Energy(stocks, "Tanda", out1) is null;
        bool corridorNext = ChecklistManual.NextCorridorReset(new DateTime(2026, 12, 24, 21, 0, 0)) == new DateTime(2026, 12, 24, 21, 30, 0)
            && ChecklistManual.NextCorridorReset(new DateTime(2026, 12, 24, 21, 30, 0)) == new DateTime(2026, 12, 26, 21, 30, 0)
            && ChecklistManual.NextCorridorReset(new DateTime(2026, 12, 27, 8, 0, 0)) == new DateTime(2026, 12, 31, 21, 30, 0);
        Console.WriteLine($"  -> Odyle energy worked out from its refills={odyleRefill}, what lies in items per character={odyleItems}, the next reset of the corridors={corridorNext}");
        Aion2Tickets.Reset();
        bool ok = supplyOk && arenaOk && dayOk && handIn && odyleRefill && odyleItems && corridorNext && missionsReset && missionsStale && stamped && firstLogin && sameDay && newcomer && maskBit2 && startedInGame && relogKeeps && remoteRead && listRead && listedEntries && deletedGone && listKept && membership && premiumKnown && plainCaps && ticketFrame && noTicket && ticketAlone && passFrame && passLevels && lostTomorrow && rules && weeklyWarn && rowReading && dungeonRefill && korean && locks && convRead && targetSide && goodsRead && missionsRead && ticks && keptUntilReset && dailyCleared && weeklyCleared && resetTimes && cooldownOk && shortKeeps && rateNotYet && rateOk && jumpOk && restartOk && listOk && truncated && gain && used && refill && notYet && bound && changed && refills && Aion2Tickets.Catalog.Count == 74;
        Console.WriteLine(ok ? "  -> OK" : "  -> FAILED");
        ServerTime.Reset();
        return ok;
    }
}
