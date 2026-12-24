using System.Globalization;
using System.Text.RegularExpressions;

namespace AionDPS.Aion2;

/// <summary>One line of the event list: a ledger row, or several kill rows of one minute bundled into one.</summary>
public sealed record WalletRow(DateTime Time, WalletCurrency Currency, long Delta, long Balance, string SourceKey, bool Star, string Detail, int Count, bool Transfer);

/// <summary>One bar of the page: a source with its bookings, or an item bought for Abyss Points with how many of it. <see cref="Sure"/>: every booking of it was checked against an amount.</summary>
public sealed record WalletBar(string SourceKey, int Item, long Amount, long Count, bool Sure);

/// <summary>
/// What the Kinah/AP page shows, worked out of the ledger rows (no window, no database): the event list with the kill rows of one minute bundled, the transfers between bound and unbound
/// Kinah (the same amount with the other sign within 3 seconds, the Kinah that changed its kind) kept out of income and expense, and what brought or cost how much, with "unknown" as a bar of its own.
/// </summary>
public static class WalletModel
{
    public const string UnknownKey = "unknown", StartKey = "start", GapKey = "gap", TransferKey = "transfer", DayKey = "day", MoreKey = "more", ShopKey = "shop";

    private static string KeyOf(WalletEntry e)
    {
        if (e.Source == WalletSource.Unknown)
        {
            return (e.Flags & WalletFlags.StartUnknown) != 0 ? StartKey : (e.Flags & WalletFlags.Gap) != 0 ? GapKey : UnknownKey;
        }

        // what extracting costs and what it brings are one thing for the player
        return (e.Source == WalletSource.DecomposeReward ? WalletSource.Decompose : e.Source).ToString().ToLowerInvariant();
    }

    /// <summary>The rows of the entries (oldest first, as given), rows of the thinned old days included.</summary>
    public static List<WalletRow> Rows(IReadOnlyList<WalletEntry> entries)
    {
        var rows = new List<WalletRow>();
        var transfer = new bool[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            WalletEntry e = entries[i];
            if (transfer[i] || e.Currency == WalletCurrency.AbyssPoints || e.Delta == 0 || (e.Flags & WalletFlags.StartUnknown) != 0)
            {
                continue;
            }

            for (int j = i + 1; j < entries.Count && j < i + 12 && entries[j].TsMs - e.TsMs <= 3000; j++)
            {
                WalletEntry o = entries[j];
                if (!transfer[j] && o.Currency != e.Currency && o.Currency != WalletCurrency.AbyssPoints && o.Delta == -e.Delta)
                {
                    transfer[i] = transfer[j] = true;
                    break;
                }
            }
        }

        var open = new Dictionary<(WalletCurrency, long), int>(); // kill rows of one minute: where they went in the list
        for (int i = 0; i < entries.Count; i++)
        {
            WalletEntry e = entries[i];
            string key = KeyOf(e);
            DateTime time = DateTimeOffset.FromUnixTimeMilliseconds(e.TsMs).LocalDateTime;
            bool star = (e.Flags & WalletFlags.FrameOnly) != 0;
            if (transfer[i])
            {
                rows.Add(new WalletRow(time, e.Currency, e.Delta, e.Balance, TransferKey, false, "", 1, true));
                continue;
            }

            if (key == "kill")
            {
                var bucket = (e.Currency, e.TsMs / 60_000);
                if (open.TryGetValue(bucket, out int at))
                {
                    WalletRow old = rows[at];
                    rows[at] = old with { Delta = old.Delta + e.Delta, Balance = e.Balance, Time = time, Count = old.Count + 1 };
                    continue;
                }

                open[bucket] = rows.Count;
            }

            int count = 1;
            if (key is "day" or "kill" && e.Detail.StartsWith("n=", StringComparison.Ordinal) && int.TryParse(e.Detail.AsSpan(2), out int n))
            {
                count = n;
            }

            rows.Add(new WalletRow(time, e.Currency, e.Delta, e.Balance, key, star, key is "day" or "kill" ? "" : e.Detail, count, false));
        }

        return rows;
    }

    /// <summary>What brought a currency (<paramref name="income"/>) or what it went on, biggest first, what nobody knows at the end. Transfers and start rows are neither. Abyss Points spent in a shop
    /// stand by the item bought when the prices add up to the booking.</summary>
    public static List<WalletBar> Bars(IEnumerable<WalletRow> rows, Func<WalletCurrency, bool> include, bool income, WalletTables tables)
    {
        var map = new Dictionary<(string Key, int Item), WalletBar>();
        void Add(string key, int item, long amount, long count, bool sure)
        {
            WalletBar old = map.GetValueOrDefault((key, item)) ?? new WalletBar(key, item, 0, 0, true);
            map[(key, item)] = old with { Amount = old.Amount + amount, Count = old.Count + count, Sure = old.Sure && sure };
        }

        foreach (WalletRow r in rows)
        {
            if (r.Transfer || r.SourceKey == StartKey || r.Delta == 0 || r.Delta > 0 != income || !include(r.Currency))
            {
                continue;
            }

            List<(int Item, long Quantity, long Price)> items = Items(r, tables);
            items.ForEach(g => Add(ShopKey, g.Item, g.Price, g.Quantity, !r.Star));
            if (items.Count == 0)
            {
                Add(r.SourceKey, 0, Math.Abs(r.Delta), r.Count, !r.Star);
            }
        }

        return map.Values.OrderBy(b => b.SourceKey == UnknownKey).ThenByDescending(b => b.Amount).ToList();
    }

    /// <summary>At most <paramref name="room"/> bars: the smaller ones become one (<see cref="MoreKey"/>, its count is how many they are); what nobody knows keeps its place at the end.</summary>
    public static List<WalletBar> Fold(List<WalletBar> bars, int room)
    {
        if (bars.Count <= room)
        {
            return bars;
        }

        List<WalletBar> unknown = bars.Where(b => b.SourceKey == UnknownKey).ToList(), known = bars.Except(unknown).ToList();
        int keep = Math.Max(1, room - unknown.Count - 1);
        List<WalletBar> rest = known.Skip(keep).ToList();
        return known.Take(keep).Append(new WalletBar(MoreKey, 0, rest.Sum(b => b.Amount), rest.Count, rest.All(b => b.Sure))).Concat(unknown).ToList();
    }

    /// <summary>Whether a row is one of the bookings a bar stands for.</summary>
    public static bool Belongs(WalletRow row, WalletBar bar, bool income, WalletTables tables) =>
        !row.Transfer && row.SourceKey == bar.SourceKey && row.Delta > 0 == income && (bar.Item == 0 ? Items(row, tables).Count == 0 : Items(row, tables).Any(g => g.Item == bar.Item));

    /// <summary>The rows of the Kinah lists and of the Abyss Points lists when there is room for <paramref name="rows"/> together: what one pair does not need the other one gets; else two fifths go to the
    /// Kinah, whose few big sources say most, and the rest to the Abyss Points with their many even ones.</summary>
    public static (int Kinah, int Points) Share(int rows, int kinah, int points)
    {
        int first = kinah + points <= rows ? kinah : Math.Min(kinah, Math.Max((int)Math.Round(rows * 0.4), rows - points));
        return (first, Math.Min(points, rows - first));
    }

    /// <summary>What Abyss Points were spent on in a shop; empty when the prices do not add up to the booking.</summary>
    private static List<(int Item, long Quantity, long Price)> Items(WalletRow row, WalletTables tables) =>
        row.Currency == WalletCurrency.AbyssPoints && Goods(row, tables) is var goods && goods.Sum(g => g.Price) == Math.Abs(row.Delta) ? goods : new();

    /// <summary>What a shop row bought (its detail: "shop 22771: 133019901x12, ..."): the item, how many of it and what that costs in the currency of the row.</summary>
    public static List<(int Item, long Quantity, long Price)> Goods(WalletRow row, WalletTables tables)
    {
        var list = new List<(int, long, long)>();
        foreach (Match m in row.SourceKey == ShopKey ? Regex.Matches(row.Detail, @"\b(\d+)x(\d+)") : Enumerable.Empty<Match>())
        {
            if (int.TryParse(m.Groups[1].Value, out int id) && long.TryParse(m.Groups[2].Value, out long quantity) && tables.Shop.TryGetValue(id, out var goods))
            {
                list.Add((goods.Item, quantity, (row.Currency == WalletCurrency.AbyssPoints ? goods.Ap : goods.Kinah) * quantity / Math.Max(1, goods.Bundle)));
            }
        }

        return list;
    }

    /// <summary>The balance over time for a chart <paramref name="columns"/> pixels wide: per pixel the highest total, so a short peak stays visible, and how much of it is bound Kinah. Before the first
    /// booking of the period stands the balance before it.</summary>
    public static (long Total, long Bound)[] Curve(IReadOnlyList<WalletEntry> entries, Func<WalletCurrency, bool> include, long t0, long t1, int columns)
    {
        List<WalletEntry> own = entries.Where(e => include(e.Currency)).ToList(), period = own.Where(e => e.TsMs >= t0).ToList();
        var balance = new long[3];
        foreach (WalletCurrency c in Enum.GetValues<WalletCurrency>())
        {
            balance[(int)c] = own.LastOrDefault(e => e.Currency == c && e.TsMs < t0)?.Balance ?? (period.Find(e => e.Currency == c) is { } first ? first.Balance - first.Delta : 0);
        }

        (long Total, long Bound) Now() => (balance.Sum(), balance[(int)WalletCurrency.KinahBound]);
        var curve = new (long Total, long Bound)[columns];
        curve[0] = Now();
        int column = 0;
        foreach (WalletEntry e in period)
        {
            int at = Math.Clamp((int)((double)(e.TsMs - t0) / Math.Max(1, t1 - t0) * (columns - 1)), 0, columns - 1);
            while (column < at)
            {
                curve[++column] = Now();
            }

            balance[(int)e.Currency] = e.Balance;
            if (Now().Total > curve[column].Total)
            {
                curve[column] = Now();
            }
        }

        while (column < columns - 1)
        {
            curve[++column] = Now();
        }

        return curve;
    }

    /// <summary>An amount in at most three digits (342 Mio, 71,3 Mio, 5,14 Mio); below a million in full.</summary>
    public static string Big(long v, string million, CultureInfo culture)
    {
        double m = v / 1e6;
        return v < 1_000_000 ? v.ToString("N0", culture) : m.ToString(m >= 100 ? "N0" : m >= 10 ? "0.#" : "0.##", culture) + " " + million;
    }

    /// <summary>The Wednesday 16:00 Korean time (07:00 UTC) resets of the weekly Abyss Points between two instants, as local times.</summary>
    public static List<DateTime> WeeklyResets(DateTime fromLocal, DateTime toLocal)
    {
        var list = new List<DateTime>();
        DateTime day = fromLocal.ToUniversalTime().Date.AddDays(-1);
        for (; day <= toLocal.ToUniversalTime().Date.AddDays(1); day = day.AddDays(1))
        {
            if (day.DayOfWeek == DayOfWeek.Wednesday)
            {
                DateTime reset = DateTime.SpecifyKind(day.AddHours(7), DateTimeKind.Utc).ToLocalTime();
                if (reset >= fromLocal && reset <= toLocal)
                {
                    list.Add(reset);
                }
            }
        }

        return list;
    }
}
