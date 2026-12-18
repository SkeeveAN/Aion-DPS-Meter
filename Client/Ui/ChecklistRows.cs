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
            // the word "corridor" alone (the client's zone name is "Abyss Corridor": Abysskorridor, Corridor d'Abysse, Corredor del Abismo, ...)
            string corridorName = language switch { "de" => "Korridor", "fr" => "Corridor", "es" or "pt" => "Corredor", "ru" => "Галерея", "ja" => "回廊", "ko" => "회랑", _ => "Corridor" };
            foreach ((int zone, Dictionary<string, string> names) in Aion2.ChecklistManual.Corridors)
            {
                string artifact = names.GetValueOrDefault(language) ?? names["en"];
                bool entered = Aion2.ChecklistManual.CorridorEntered(character.Name, zone, now);
                int ticket = zone switch { 503001 => 10000002, 503002 => 10000003, _ => 10000001 };
                if (!entered && character.Tickets.TryGetValue(ticket, out Aion2.TicketValue time))
                {
                    entered = time.TimeMs is > 0 and < Aion2.ChecklistManual.CorridorFullMs
                        || (time.TimeMs == 0 && Aion2.ChecklistManual.CorridorGranted(character.Name, zone, now));
                }

                if (!entered && Aion2.ChecklistManual.CorridorClosed(character.Name, zone, now))
                {
                    // the game gave no time for this corridor at the Abyss join: it says "Unavailable" there as well
                    string closed = language switch { "de" => "Nicht verfügbar", "fr" => "Indisponible", "es" => "No disponible", "ru" => "Недоступно", "pt" => "Uso Indisponível", "ja" => "利用不可", "ko" => "이용 불가", _ => "Unavailable" };
                    rows.Add(new ChecklistRow("corridor:" + zone, ChecklistGroup.Overview, corridorName + ": " + artifact + " (" + closed + ")", 0, 0, false, true));
                    continue;
                }

                rows.Add(new ChecklistRow("corridor:" + zone, ChecklistGroup.Overview, corridorName + ": " + artifact, entered ? 1 : 0, 1, false, true));
            }
        }

        // the mandatory tasks of the home region as one counter of five (the count read last, or 0 as an estimate when a daily reset came since)
        bool stale = character.Tickets.TryGetValue(Aion2.Aion2Tickets.MissionsId, out Aion2.TicketValue missions) && Aion2.Aion2Tickets.MissionsStale(missions, DateTime.Now);
        string region = loc[character.ServerId / 1000 == 2 ? "Checklist.RegionAsmodian" : "Checklist.RegionElyos"];
        rows.Add(new ChecklistRow("daily:missions", ChecklistGroup.Daily, string.Format(CultureInfo.CurrentCulture, loc["Checklist.DailyTasks"], region), stale ? 0 : missions.Count, Aion2.Aion2Tickets.MissionsPerDay, stale, true));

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
        foreach ((string key, int id, int cap, string label) in new[]
        {
            ("weekly:transcendence", asmodian ? Aion2.Aion2Missions.TranscendenceAsmodian : Aion2.Aion2Missions.TranscendenceElyos, Aion2.Aion2Missions.TranscendenceCap, loc["Checklist.WeeklyTranscendence"]),
            ("weekly:shugofesta", asmodian ? Aion2.Aion2Missions.ShugoFestivalAsmodian : Aion2.Aion2Missions.ShugoFestivalElyos, Aion2.Aion2Missions.ShugoFestivalCap, loc["Checklist.WeeklyShugoFestival"]),
        })
        {
            if (character.Tickets.TryGetValue(id, out Aion2.TicketValue runs))
            {
                rows.Add(new ChecklistRow(key, ChecklistGroup.Weekly, label, runs.TimeMs >= weeklyResetMs ? Math.Min(runs.Count, cap) : 0, cap, false, true));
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
