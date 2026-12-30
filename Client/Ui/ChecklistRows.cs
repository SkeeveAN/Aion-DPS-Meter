using System.Globalization;

namespace AionDPS.Ui;

public enum ChecklistGroup { Overview, Daily, Weekly }

/// <summary>One counter of the checklist (entries, daily tasks, weekly counters). The checklist window and the dashboard widget "Checklist" draw the same rows, so the numbers always agree.</summary>
public enum ChecklistState { Open, ExtraOnly, Done, Locked }

/// <summary>One counter of the checklist (entries, daily tasks, weekly counters). The checklist window and the dashboard widget "Checklist" draw the same rows, so the numbers always agree.
/// <c>Count</c> is what the source gives: for <c>CountsUp</c> rows (corridors, daily tasks, scrolls, conversions) what is already done, for the others (the entry tickets) what is left.
/// Everything that is drawn comes from the three derived values below, so every place reads a row the same way: <see cref="Used"/> / <see cref="Cap"/> and the extra tickets in brackets.</summary>
public sealed record ChecklistRow(string Key, ChecklistGroup Group, string Label, int Count, int Cap, bool Estimated, bool CountsUp, int Bonus = 0, Aion2.TicketDef? Def = null, Aion2.ChecklistManual.Counter? Manual = null, bool Locked = false)
{
    /// <summary>What is used up (done) of the free entries, 0 where the counter is locked.</summary>
    public int Used => Locked ? 0 : CountsUp ? Count : Math.Max(0, Cap - Count);

    /// <summary>The free entries still there (they do not carry over to the next week).</summary>
    public int FreeLeft => Locked ? 0 : Math.Max(0, Cap - Used);

    /// <summary>The extra tickets still there (they do carry over).</summary>
    public int Extra => Locked ? 0 : Bonus;

    public ChecklistState State => Locked ? ChecklistState.Locked : FreeLeft > 0 ? ChecklistState.Open : Extra > 0 ? ChecklistState.ExtraOnly : ChecklistState.Done;
}

/// <summary>The counters of one character and the choice of the player which elements the widget shows (one small switch in front of each element in the checklist).</summary>
public static class ChecklistRows
{
    private static readonly int[] OverviewIds = { 1, 8, 4, 80000001 };
    public const int DailyDungeonTicket = 101;

    /// <summary>What the widget shows as long as the player has not chosen: the Odyle energy and the four entry counters, as it always was.</summary>
    private static readonly string[] DefaultKeys = { "odyle", "ticket:1", "ticket:4", "ticket:8", "ticket:101" };

    /// <summary>The ten event missions of the season missions are one switch for the widget (all or none): their rows share the key "event".</summary>
    public const string EventPickKey = "event";

    private static string PickKeyOf(string key) => key.StartsWith("weekly:event", StringComparison.Ordinal) ? EventPickKey : key;

    public static bool IsPicked(string key)
    {
        key = PickKeyOf(key);
        List<string>? chosen = MeterSettings.Load().ChecklistWidgetItems;
        return (chosen ?? DefaultKeys.ToList()).Contains(key);
    }

    public static void SetPicked(string key, bool on)
    {
        key = PickKeyOf(key);
        MeterSettings settings = MeterSettings.Load();
        List<string> chosen = settings.ChecklistWidgetItems ?? DefaultKeys.ToList();
        chosen.Remove(key);
        if (on)
        {
            chosen.Add(key);
        }

        settings.ChecklistWidgetItems = chosen;
        settings.Save();
    }

    /// <summary>The entries of Shugofesta, the Dimensional Invasion and the daily dungeon are one counter for the whole account (the game's ticket says "per server"): every character of the account shows the
    /// reading of the one that was seen last, with the time of that reading, so a character that has not been in game for days no longer shows its old number.</summary>
    private static (Aion2.TicketValue Value, DateTime SeenAt, bool Found) AccountReading(Aion2.TicketCharacter character, Aion2.TicketDef def, DateTime seenAt)
    {
        bool own = character.Tickets.TryGetValue(def.Id, out Aion2.TicketValue ownValue);
        if (!def.PerServer || character.Account is not { Length: > 0 } account)
        {
            return (ownValue, seenAt, own);
        }

        Aion2.TicketCharacter? best = Aion2.Aion2Tickets.Snapshot()
            .Where(c => c.Account == account && c.Tickets.ContainsKey(def.Id))
            .OrderByDescending(c => c.SavedAt).FirstOrDefault();
        if (best is not null && (!own || best.SavedAt > seenAt))
        {
            return (best.Tickets[def.Id], best.SavedAt, true);
        }

        return (ownValue, seenAt, own);
    }

    public static List<ChecklistRow> Build(Aion2.TicketCharacter character, DateTime seenAt, DateTime now, bool premium, string language)
    {
        LocalizationManager loc = LocalizationManager.Instance;
        var rows = new List<ChecklistRow>();
        int CapOf(Aion2.TicketDef def) => premium && def.SubscribeMax > def.Max ? def.SubscribeMax : def.Max;

        foreach (int id in OverviewIds)
        {
            if (Aion2.Aion2Tickets.Find(id) is not { } def)
            {
                continue;
            }

            (Aion2.TicketValue reading, DateTime readAt, bool has) = AccountReading(character, def, seenAt);
            if (!(has || Aion2.Aion2Tickets.IsLocked(character, id)))
            {
                continue;
            }

            bool locked = Aion2.Aion2Tickets.IsLocked(character, id); // the level is too low: grey, 0 / cap
            Aion2.TicketValue own = locked || !has ? default : reading;
            int count = locked ? 0 : Aion2.Aion2Tickets.Expected(def, own.Count, readAt, now, premium);
            rows.Add(new ChecklistRow("ticket:" + id, ChecklistGroup.Overview, def.ShortIn(language), count, Math.Max(CapOf(def), count), count != own.Count, false, locked ? 0 : own.Bonus, def, null, locked));
        }

        // the three Abyss Corridors (from level 45: below it there is no Abyss), one row each (0 / 1 = not entered yet since the Thursday / Saturday 21:30 reset). Entered = the zone frame said so,
        // or the game's usage time of the corridor is used in part, or it is 0 after the full time was seen (see ChecklistManual.NoteCorridorTime).
        if (character.Level == 0 || character.Level >= Aion2.Aion2Tickets.CorridorMinLevel)
        {
            // one row for the entries of the Abyss Corridors: as many as artifacts the own side holds (1 to 3; 1 when it holds none, the game still opens a corridor map). The game no longer says
            // which corridor a visit was (one zone id for all, no usage time per corridor), so the artifacts are not named.
            int limit = Aion2.ChecklistManual.CorridorEntryLimit(character.Name, now);
            int visits = Aion2.ChecklistManual.CorridorEntryCount(character.Name, now);
            int cap = limit > 0 ? limit : Math.Max(1, visits);
            rows.Add(new ChecklistRow("corridor:entries", ChecklistGroup.Overview, loc["Checklist.CorridorEntries"], Math.Min(visits, cap), cap, false, true));
        }

        // the mandatory tasks of the home region as one counter of five (the count read last, or 0 as an estimate when a daily reset came since)
        bool stale = character.Tickets.TryGetValue(Aion2.Aion2Tickets.MissionsId, out Aion2.TicketValue missions) && Aion2.Aion2Tickets.MissionsStale(missions, DateTime.Now);
        string region = loc[character.ServerId / 1000 == 2 ? "Checklist.RegionAsmodian" : "Checklist.RegionElyos"];
        rows.Add(new ChecklistRow("daily:missions", ChecklistGroup.Daily, string.Format(CultureInfo.CurrentCulture, loc["Checklist.DailyTasks"], region), stale ? 0 : missions.Count, Aion2.Aion2Tickets.MissionsPerDay, stale, true));

        // the limits of the day: a stand from before the last reset (or a list of supply requests that has ended) is yesterday's
        long atMs = new DateTimeOffset(now).ToUnixTimeMilliseconds();
        long dayMs = Aion2.Aion2Tickets.Find(4) is { } clock && Aion2.Aion2Tickets.NextReset(clock, now) is { } nextDay ? new DateTimeOffset(nextDay.AddDays(-1)).ToUnixTimeMilliseconds() : 0;
        void Supply(string key, ChecklistGroup group, int id)
        {
            if (character.Tickets.TryGetValue(id, out Aion2.TicketValue supply))
            {
                rows.Add(new ChecklistRow(key, group, loc["Checklist.Supply"], supply.TimeMs > atMs ? supply.Count : 0, Aion2.Aion2Limits.SupplyMax, false, true));
            }
        }

        Supply("daily:supply", ChecklistGroup.Daily, Aion2.Aion2Limits.SupplyDailyId);
        bool limitsRead = character.Tickets.TryGetValue(Aion2.Aion2Limits.KinahId, out Aion2.TicketValue fightKinah);
        if (limitsRead)
        {
            rows.Add(new ChecklistRow("daily:kinah", ChecklistGroup.Daily, loc["Checklist.FightKinah"], fightKinah.TimeMs >= dayMs ? fightKinah.Count : 0, Aion2.Aion2Limits.KinahMax, false, true));
        }

        // the gathering limit is one for all characters of a server: the newest reading of any of them
        Aion2.TicketValue gathered = Aion2.Aion2Tickets.Snapshot().Append(character).Where(c => c.ServerId == character.ServerId && c.Account == character.Account)
            .Select(c => c.Tickets.TryGetValue(Aion2.Aion2Limits.GatherId, out Aion2.TicketValue g) ? g : default).MaxBy(g => g.TimeMs);
        if (gathered.TimeMs > 0)
        {
            rows.Add(new ChecklistRow("daily:gather", ChecklistGroup.Daily, loc["Checklist.GatherLimit"], gathered.TimeMs >= dayMs ? gathered.Count : 0, Aion2.Aion2Limits.GatherMax, false, true));
        }

        // weekly: the "Daily Dungeon" counter (cap 14, extra entries behind it as the bonus), the scroll purchases, the trade guild, the season points, the conversions
        Aion2.ChecklistManual.State shared = Aion2.ChecklistManual.Get(Aion2.ChecklistManual.SharedKey, now);
        bool dungeonLocked = Aion2.Aion2Tickets.IsLocked(character, DailyDungeonTicket);
        if (Aion2.Aion2Tickets.Find(DailyDungeonTicket) is { } dungeon && AccountReading(character, dungeon, seenAt) is var (dungeonReading, dungeonAt, dungeonHas) && (dungeonLocked || dungeonHas))
        {
            Aion2.TicketValue value = dungeonLocked ? default : dungeonReading;
            int count = dungeonLocked ? 0 : Aion2.Aion2Tickets.Expected(dungeon, value.Count, dungeonAt, now, premium);
            rows.Add(new ChecklistRow("ticket:" + DailyDungeonTicket, ChecklistGroup.Weekly, dungeon.ShortIn(language), count, Math.Max(dungeon.Max, count), count != value.Count, false, value.Bonus, dungeon, null, dungeonLocked));
        }

        rows.Add(new ChecklistRow("weekly:verteron", ChecklistGroup.Weekly, ChecklistWindow.ScrollName("verteron", language, loc["Checklist.ScrollVerteron"]), Aion2.ChecklistManual.VerteronCount(shared), Aion2.ChecklistManual.VerteronMax, false, true));
        if (character.Level == 0 || character.Level >= Aion2.Aion2Tickets.CorridorMinLevel)
        {
            rows.Add(new ChecklistRow("weekly:abyss", ChecklistGroup.Weekly, ChecklistWindow.ScrollName("abyss", language, loc["Checklist.ScrollAbyss"]), Aion2.ChecklistManual.AbyssCount(shared), Aion2.ChecklistManual.AbyssMax, false, true));
        }
        if (character.Level == 0 || character.Level >= Aion2.Aion2Tickets.CorridorMinLevel)
        {
            // the scroll merchant of the Middle Abyss: the scroll of the own base (5 a week) and the Battlescar Abyss scroll (2 a week)
            rows.Add(new ChecklistRow("weekly:middle", ChecklistGroup.Weekly, ChecklistWindow.ScrollName(Aion2.ChecklistManual.MiddleFromEast(shared) ? "middle_east" : "middle_west", language, loc["Checklist.ScrollMiddle"]), Aion2.ChecklistManual.MiddleCount(shared), Aion2.ChecklistManual.MiddleMax, false, true));
            rows.Add(new ChecklistRow("weekly:middlescar", ChecklistGroup.Weekly, ChecklistWindow.ScrollName("middle_scar", language, loc["Checklist.ScrollMiddleScar"]), Aion2.ChecklistManual.MiddleScarCount(shared), Aion2.ChecklistManual.MiddleScarMax, false, true));
            // the scroll merchant of the Outer Abyss: each side sells one scroll (Elyos: Dukysas Fortress, Asmodians: Krotan Fortress), 12 a week
            bool asmodianSide = character.ServerId / 1000 == 2;
            rows.Add(new ChecklistRow("weekly:outer", ChecklistGroup.Weekly, ChecklistWindow.ScrollName(asmodianSide ? "outer_asmodian" : "outer_elyos", language, loc["Checklist.ScrollOuter"]), Aion2.ChecklistManual.OuterCount(shared), Aion2.ChecklistManual.OuterMax, false, true));
        }
        // 4 a week per character and 16 per server, 20 together; each counts only while its reset time lies ahead
        long nowMs = new DateTimeOffset(DateTime.UtcNow, TimeSpan.Zero).ToUnixTimeMilliseconds();
        int bought = 0;
        foreach ((int id, int limit) in new[] { (Aion2.Aion2Tickets.ShopOdyleId, Aion2.Aion2Tickets.ShopOdylePerCharacter), (Aion2.Aion2Tickets.ShopOdyleServerId, Aion2.Aion2Tickets.ShopOdylePerServer) })
        {
            if (character.Tickets.TryGetValue(id, out Aion2.TicketValue shop) && shop.TimeMs > nowMs)
            {
                bought += Math.Min(shop.Count, limit);
            }
        }

        rows.Add(new ChecklistRow("weekly:shopodyle", ChecklistGroup.Weekly, loc["Checklist.ShopOdyle"], bought, Aion2.Aion2Tickets.ShopOdyleMax, false, true));
        if (character.Tickets.TryGetValue(Aion2.Aion2Tickets.WeeklyPointsId, out Aion2.TicketValue weekly))
        {
            int points = weekly.TimeMs >= new DateTimeOffset(Aion2.ChecklistManual.LastWeeklyReset(now)).ToUnixTimeMilliseconds() ? Math.Min(weekly.Count, Aion2.Aion2Tickets.WeeklyPointsMax) : 0; // a stand from before the last weekly reset is last week's
            rows.Add(new ChecklistRow("weekly:points", ChecklistGroup.Weekly, loc["Checklist.WeeklyPoints"], points, Aion2.Aion2Tickets.WeeklyPointsMax, false, true));
        }

        // the runs of the week of this character: Transcendence dungeon (10) and Shugo Festival (9), read from the achievements list of the login (so runs without the meter count too); a stand from before the last weekly reset is last week's
        bool asmodian = character.ServerId / 1000 == 2;
        long weeklyResetMs = new DateTimeOffset(Aion2.ChecklistManual.LastWeeklyReset(now)).ToUnixTimeMilliseconds();
        foreach ((string key, string counter, string label) in new[] { ("weekly:transcendence", "transcendence", loc["Checklist.WeeklyTranscendence"]), ("weekly:shugofesta", "shugofestival", loc["Checklist.WeeklyShugoFestival"]),
            ("weekly:bosses", "fieldbosses", loc["Checklist.FieldBosses"]), ("weekly:odyle", "abyssodyle", loc["Checklist.AbyssOdyle"]), ("weekly:monsters", "abyssmonsters", loc["Checklist.AbyssMonsters"]) })
        {
            (int id, int cap) = Aion2.Aion2Missions.Counter(counter, asmodian);
            if (id != 0 && character.Tickets.TryGetValue(id, out Aion2.TicketValue runs))
            {
                rows.Add(new ChecklistRow(key, ChecklistGroup.Weekly, label, runs.TimeMs >= weeklyResetMs ? Math.Min(runs.Count, cap) : 0, cap, false, true));
            }
        }

        Supply("weekly:supply", ChecklistGroup.Weekly, Aion2.Aion2Limits.SupplyWeeklyId);
        // the arena rewards of the week: the game sends a counter only to characters that have one, so without it nothing was done yet
        foreach ((int kind, int cap, string arena, string reward) in Aion2.Aion2Limits.Arena)
        {
            if (limitsRead)
            {
                Aion2.TicketValue won = character.Tickets.GetValueOrDefault(Aion2.Aion2Limits.ArenaId + kind);
                rows.Add(new ChecklistRow("weekly:arena" + kind, ChecklistGroup.Weekly, loc[arena] + HubLook.Marks.Colon + loc[reward], won.TimeMs >= weeklyResetMs ? Math.Min(won.Count, cap) : 0, cap, false, true));
            }
        }

        // the weekly missions of the "Event" tab of the season missions: a row each while the event runs; a stand from before the last weekly reset is last week's
        int eventFirst = asmodian ? Aion2.Aion2Missions.EventFirstAsmodian : Aion2.Aion2Missions.EventFirstElyos;
        for (int i = 0; i < Aion2.Aion2Missions.EventTargets.Length; i++)
        {
            // while the event runs every character has the ten (open until a login brought the counters); after its end none
            if (Aion2.Aion2Missions.EventRunning(DateTime.UtcNow))
            {
                character.Tickets.TryGetValue(eventFirst + i * Aion2.Aion2Missions.EventStep, out Aion2.TicketValue eventRuns);
                int cap = Aion2.Aion2Missions.EventTargets[i];
                rows.Add(new ChecklistRow("weekly:event" + i, ChecklistGroup.Weekly, loc["Checklist.Event." + i], eventRuns.TimeMs >= weeklyResetMs ? Math.Min(eventRuns.Count, cap) : 0, cap, false, true));
            }
        }

        // the two conversions come from the game; the hand tick stays for what the meter did not see
        Aion2.ChecklistManual.State own2 = Aion2.ChecklistManual.Get(character.Name, now);
        int convertBig = own2.ConvertBig;
        int convertSmall = own2.ConvertSmall;
        if (character.Tickets.TryGetValue(Aion2.Aion2Tickets.ConvertServerId, out Aion2.TicketValue serverConvert) && serverConvert.TimeMs > nowMs)
        {
            convertBig = Math.Max(convertBig, Math.Min(serverConvert.Count, Aion2.ChecklistManual.ConvertBigMax));
        }

        if (character.Tickets.TryGetValue(Aion2.Aion2Tickets.ConvertCharacterId, out Aion2.TicketValue characterConvert) && characterConvert.TimeMs > nowMs)
        {
            convertSmall = Math.Max(convertSmall, Math.Min(characterConvert.Count, Aion2.ChecklistManual.ConvertSmallMax));
        }

        rows.Add(new ChecklistRow("weekly:convertbig", ChecklistGroup.Weekly, loc["Checklist.ConvertBig"], convertBig, Aion2.ChecklistManual.ConvertBigMax, false, true, 0, null, Aion2.ChecklistManual.Counter.ConvertBig));
        rows.Add(new ChecklistRow("weekly:convertsmall", ChecklistGroup.Weekly, loc["Checklist.ConvertSmall"], convertSmall, Aion2.ChecklistManual.ConvertSmallMax, false, true, 0, null, Aion2.ChecklistManual.Counter.ConvertSmall));
        return rows;
    }
}
