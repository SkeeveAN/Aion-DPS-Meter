namespace AionDPS.Aion2;

/// <summary>One line of the event list: a ledger row, or several kill rows of one minute bundled into one.</summary>
public sealed record WalletRow(DateTime Time, WalletCurrency Currency, long Delta, long Balance, string SourceKey, bool Star, string Detail, int Count, bool Transfer);

/// <summary>The total of one source in the sums list.</summary>
public sealed record WalletSum(string SourceKey, bool Star, long Income, long Expense, int Count);

/// <summary>
/// What the Kinah/AP page shows, worked out of the ledger rows (no window, no database): the event list with the kill rows of one minute bundled, the transfers between bound and unbound
/// Kinah (the same amount with the other sign within 3 seconds, the Kinah that changed its kind) kept out of income and expense, and the sums per source with "unknown" as a group of its own.
/// </summary>
public static class WalletModel
{
    public const string UnknownKey = "unknown", StartKey = "start", GapKey = "gap", TransferKey = "transfer", DayKey = "day";

    private static string KeyOf(WalletEntry e)
    {
        if (e.Source == WalletSource.Unknown)
        {
            return (e.Flags & WalletFlags.StartUnknown) != 0 ? StartKey : (e.Flags & WalletFlags.Gap) != 0 ? GapKey : UnknownKey;
        }

        return e.Source.ToString().ToLowerInvariant();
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

    /// <summary>The sums per source of the rows of the chosen currencies (transfers and start rows are not income or expense), biggest first, "unknown" among them but never mixed into another.</summary>
    public static List<WalletSum> Sums(IEnumerable<WalletRow> rows, Func<WalletCurrency, bool> include)
    {
        var map = new Dictionary<string, (long In, long Out, int N, bool Star)>();
        foreach (WalletRow r in rows)
        {
            if (r.Transfer || r.SourceKey == StartKey || r.Delta == 0 || !include(r.Currency))
            {
                continue;
            }

            string key = r.SourceKey == GapKey ? UnknownKey : r.SourceKey;
            (long a, long b, int n, bool star) = map.GetValueOrDefault(key);
            map[key] = (r.Delta > 0 ? a + r.Delta : a, r.Delta < 0 ? b + r.Delta : b, n + r.Count, star || r.Star);
        }

        return map.Select(kv => new WalletSum(kv.Key, kv.Value.Star, kv.Value.In, kv.Value.Out, kv.Value.N)).OrderByDescending(s => s.Income - s.Expense).ToList();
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
