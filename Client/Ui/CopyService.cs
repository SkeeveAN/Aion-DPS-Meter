using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.Combat.Sources;
using AionDPS.Data;
using AionDPS.History;
using AionDPS.Update;
using AionDPS.Upload;
using VelopackUpdateInfo = Velopack.UpdateInfo;

namespace AionDPS.Ui;

/// <summary>Moved out of the main window: Copy.</summary>
internal sealed class CopyService
{
    private readonly AppCore _h;

    public CopyService(AppCore host) => _h = host;

    /// <summary>The skills used, effects and stagger of the stored fight on screen (history mode), under _h session's ids.</summary>
    internal FightExtras? _historyExtras;

    /// <summary>Viewed session: replay id -> id in the live capture, so the details window can look up rotation and buffs.</summary>
    internal Dictionary<int, int> _historyLiveIds = new();

    /// <summary>The directory the replay data is read from: the live capture, also while a stored session is on view (its ids are the live ids).</summary>
    internal Aion2.Aion2EntityDirectory? ReplayDirectory => (_h._historyMode ? _h._liveSource : _h._source)?.Entities as Aion2.Aion2EntityDirectory;

    /// <summary>Which chunk (see ChunkChatLineParts) CopyChatLineChunk hands out next, and for
    /// which exact chunk set - reset to 0 the moment the underlying text changes (more damage
    /// since the last copy, a different target selected, etc.) rather than silently continuing a
    /// stale cycle against numbers that no longer match what's on screen.</summary>
    internal List<string> _lastChatChunks = new();

    internal int _nextChatChunkIndex;

    /// <summary>
    /// The ".dmg" in-game command's clipboard payload, exact format specified by the user: a
    /// single comma-separated run (not one row per line) of "name, total [dps]" tuples,
    /// e.g. "Mitzuhiko, 3.123.456 [3.145], Mitzuhiki, 3.123.455 [3.144]", ranked by damage
    /// descending -- independent of whatever order/filter the grid itself is currently showing.
    /// Both the damage total and the DPS figure use Aion's own "." thousands-grouping style for visual consistency with what the game itself
    /// would show, not because DPS is naturally an integer -- it's rounded to match.
    /// </summary>
    /// <summary>Aion's own chat box rejects a paste outright once the resulting line would be too
    /// long, rather than truncating it - reported by the user as "pasting did nothing at all".
    /// Empirically confirmed by the user: a manually-typed 255-character line went through fine,
    /// a pasted ~275-character line didn't. Per the user, 255 exactly - the confirmed-working
    /// boundary itself, not a margin below it.</summary>
    internal const int ChatLineCharLimit = 255;

    internal static readonly NumberFormatInfo DotGroupedNumberFormat = new() { NumberGroupSeparator = "." };

    internal void ShowPlayerDetails(PlayerRow row)
    {
        // Taken mode: what hit _h player over the fight on screen, and how they died.
        if (_h._takenMode)
        {
            var hits = _h.MeterRows.HostileHitsTaken(_h.MeterRows._takenSpan).Where(ev => ev.TargetObjectId == row.ObjectId).ToList();
            new PlayerDetailsWindow(row.Name, row.ClassName, row.Faction, hits,
                id => _h._source?.Entities.NameFor(id) ?? _h.MeterRows.MonsterName(id), deaths: _h.MeterRows._deathsById.GetValueOrDefault(row.ObjectId), taken: true)
            {
                Owner = _h.OwnerWindow, // a window of its own when the meter window is hidden (the new interface): it stays when the hub is minimized
                WindowStartupLocation = _h.OwnerWindow is not null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            }.Show();
            return;
        }

        var mine = _h._aggregator.Events.Where(ev => ev.SourceObjectId == row.ObjectId).ToList();

        DateTime? fightStart = _h._aggregator.Events.Count > 0 ? _h._aggregator.Events.Min(ev => ev.Timestamp) : null;
        DateTime? fightEnd = _h._aggregator.Events.Count > 0 ? _h._aggregator.Events.Max(ev => ev.Timestamp) : null;
        FightExtras? extras = _h._historyMode
            ? _historyExtras
            : fightStart is DateTime from && fightEnd is DateTime to
                ? ReplayDirectory?.Combat.Slice(from, to, _h.MeterRows.ResolveDisplayName, _h.SessionData.ReplayKeeps, _h.SessionData.ReplayHp)
                : null;
        new PlayerDetailsWindow(row.Name, row.ClassName, row.Faction, mine,
            id => _h._source?.Entities.NameFor(id) ?? _h.MeterRows.MonsterName(id) ?? _h.MeterRows.ResolveDisplayName(id), heals: _h._healMode, fightEvents: _h._aggregator.Events,
            extras: extras, playerId: _h._historyMode ? _historyLiveIds.GetValueOrDefault(row.ObjectId, row.ObjectId) : row.ObjectId, fightStart: fightStart, fightEnd: fightEnd,
            replay: _h.SessionData.BuildReplayData(extras, fightStart, fightEnd, _h._aggregator.Events), seen: _h.MeterRows.SeenInfoOf(row))
        {
            Owner = _h.OwnerWindow,
            WindowStartupLocation = _h.OwnerWindow is not null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        }.Show();
    }

    /// <summary>The Discord table of a list of rows (name, class, level, damage, DPS), empty without rows.</summary>
    internal string DamageTable(IEnumerable<PlayerRow> source)
    {
        var ranked = source.OrderByDescending(r => r.Damage).ToList();
        var rows = ranked
            .Select(r => (IReadOnlyList<string>)new[]
            {
                r.ShownName,
                r.ClassDisplay,
                r.Level > 0 ? r.Level.ToString() : "",
                r.Damage.ToString("N0", DotGroupedNumberFormat),
                r.DpsDisplay,
            })
            .ToList();

        LocalizationManager loc = LocalizationManager.Instance;
        return AsciiTable.Render(
            new[] { loc["Main.ColumnName"], loc["History.ColumnClass"], loc["Hub.Stats.Level"], loc["Main.Overlay.ColDamage"], "DPS" },
            rows,
            new[] { false, false, true, true, true });
    }

    /// <summary>Guards Clipboard.SetText against an empty result -- shared by CopyRowsToClipboard
    /// and the ".dmg" in-game command, same as the pre-existing "if (sb.Length > 0)" check.</summary>
    internal void CopyTextToClipboardIfAny(string text, string whatWasEmpty)
    {
        if (text.Length == 0)
        {
            // Reported by the user as "clicking String puts nothing on the clipboard". It did
            // exactly what it was told to -- the loot summary only counts Unique and above, so a
            // run without such a drop produces an empty string -- but silently doing nothing is
            // indistinguishable from a broken button. Say which, instead.
            ThemedMessageBox.Show(_h.OwnerWindow, whatWasEmpty, LocalizationManager.Instance["Copy.Empty"],
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            // The clipboard is a single system-wide resource and any other process can hold it
            // open for a moment; SetText then throws instead of waiting. Unhandled, that took the
            // whole meter down mid-raid for something as minor as a failed copy.
            ThemedMessageBox.Show(_h.OwnerWindow, $"{LocalizationManager.Instance["Copy.Busy"]}\n\n{ex.Message}",
                LocalizationManager.Instance["Copy.Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Copies ONE chat-line chunk per call, cycling back to the first after the last -
    /// per the user, reported twice: even a single joined multi-line clipboard payload (each line
    /// individually well under ChatLineCharLimit) still failed to paste into Aion chat at all the
    /// moment it contained more than one line, exactly like the earlier over-length single-line
    /// case did. Aion's chat box apparently rejects (or otherwise cannot handle) a pasted string
    /// containing a newline at all, not just an over-long one - so each clipboard payload here is
    /// now genuinely a single line, the one shape already confirmed to work, and the user pastes
    /// each part in turn instead of hoping the game splits a multi-line paste into several
    /// messages on its own.</summary>
    internal void CopyChatLineChunk(List<string> chunks, string whatWasEmpty)
    {
        if (chunks.Count == 0)
        {
            ThemedMessageBox.Show(_h.OwnerWindow, whatWasEmpty, LocalizationManager.Instance["Copy.Empty"],
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!chunks.SequenceEqual(_lastChatChunks))
        {
            _lastChatChunks = chunks;
            _nextChatChunkIndex = 0;
        }

        int index = _nextChatChunkIndex % chunks.Count;
        try
        {
            Clipboard.SetText(chunks[index]);
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            ThemedMessageBox.Show(_h.OwnerWindow, $"{LocalizationManager.Instance["Copy.Busy"]}\n\n{ex.Message}",
                LocalizationManager.Instance["Copy.Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _nextChatChunkIndex = index + 1;
        _h.Uploads.ShowUploadStatus(chunks.Count > 1
            ? $"Copied part {index + 1}/{chunks.Count} - paste it, then click Copy again for the next part."
            : "Copied to clipboard.");
    }

    /// <summary>Splits already-formatted "one entry per row" strings into lines that each fit
    /// under <see cref="ChatLineCharLimit"/> (joined by ", " within a line, same as the
    /// unsplit format before _h existed) - multiple lines are meant to be pasted into Aion
    /// chat and sent one at a time, not as a single paste.</summary>
    internal static List<string> ChunkChatLineParts(IReadOnlyList<string> parts, int limit)
    {
        var lines = new List<string>();
        var current = new StringBuilder();
        foreach (string part in parts)
        {
            int prospectiveLength = current.Length == 0 ? part.Length : current.Length + 2 + part.Length;
            if (current.Length > 0 && prospectiveLength > limit)
            {
                lines.Add(current.ToString());
                current.Clear();
            }

            if (current.Length > 0)
            {
                current.Append(", ");
            }

            current.Append(part);
        }

        if (current.Length > 0)
        {
            lines.Add(current.ToString());
        }

        return lines;
    }

    /// <summary>
    /// The copy hotkey: the list as the chosen mode shows it, ranked by its total, "Name: total (rate)" - damage with its iDPS, healing with its iHPS, damage taken with its
    /// iTaken; All in One (both kinds) "Name: damage (iDPS, iHPS, iTaken)". The rates are over the same span as the table's, so iHPS and iTaken follow from the damage and its rate.
    /// </summary>
    internal List<string> BuildModeCopyText()
    {
        var ranked = _h._rows.OrderByDescending(r => r.Damage).ToList();
        bool all = _h._mode is AppCore.MeterMode.All or AppCore.MeterMode.AllCompact;
        string Number(double v) => Math.Round(v).ToString("N0", DotGroupedNumberFormat);
        var parts = new List<string>(ranked.Count);
        foreach (PlayerRow row in ranked)
        {
            string rate = row.Dps is double d ? Number(d) : "n/a";
            if (all)
            {
                double? seconds = row.Dps is double r && r > 0 ? row.Damage / r : null;
                string heal = seconds is double sec && sec > 0 ? Number(row.Healing / sec) : "n/a";
                string taken = seconds is double sec2 && sec2 > 0 ? Number(row.DamageTaken / sec2) : "n/a";
                parts.Add($"{row.ShownName}: {Number(row.Damage)} ({rate}, {heal}, {taken})");
            }
            else
            {
                parts.Add($"{row.ShownName}: {Number(row.Damage)} ({rate})");
            }
        }

        return ChunkChatLineParts(parts, ChatLineCharLimit);
    }

    internal List<string> BuildDmgRankingText()
    {
        var ranked = _h._rows.OrderByDescending(r => r.Damage).ToList();
        var parts = new List<string>(ranked.Count);
        for (int i = 0; i < ranked.Count; i++)
        {
            PlayerRow row = ranked[i];
            string damageText = row.Damage.ToString("N0", DotGroupedNumberFormat);
            string dpsText = row.Dps is double dps
                ? Math.Round(dps).ToString("N0", DotGroupedNumberFormat)
                : "n/a";
            parts.Add($"{row.ShownName}, {damageText} [{dpsText}]");
        }

        return ChunkChatLineParts(parts, ChatLineCharLimit);
    }

    /// <summary>The chat line of a list of rows (the meter's own rows, or the rows of a boss of the last instance), with the boss in front when there is one.</summary>
    internal List<string> BuildDmgChatLine(IEnumerable<PlayerRow> source, string? bossName)
    {
        var ranked = source.OrderByDescending(r => r.Damage).ToList();
        var parts = new List<string>(ranked.Count);
        foreach (PlayerRow row in ranked)
        {
            string damageText = row.Damage.ToString("N0", DotGroupedNumberFormat);
            string dpsText = row.Dps is double dps
                ? Math.Round(dps).ToString("N0", DotGroupedNumberFormat)
                : "n/a";
            parts.Add($"{row.ShownName} {damageText} ({dpsText})");
        }

        if (parts.Count == 0)
        {
            return new List<string>();
        }

        List<string> lines = ChunkChatLineParts(parts, ChatLineCharLimit);
        if (bossName is not null)
        {
            lines[0] = $"{ShownNames.Of(bossName)}: {lines[0]}";
        }

        return lines;
    }

    /// <summary>
    /// Copy's payload in the Damage view: one line, "Name Damage (DPS)" per entry, entries joined
    /// by ", " and ranked by damage descending regardless of how the grid is currently sorted --
    /// format specified by the user for pasting straight into the Aion chat box. Deliberately
    /// leaner than BuildDmgRankingText (the hotkey's payload, which brackets the DPS): both stay as their own specified formats rather than
    /// one being bent into the other. Numbers use Aion's own "." thousands grouping, and a row
    /// whose DPS is undefined (single hit, no elapsed time -- see DpsCalculator) shows "n/a"
    /// rather than a fabricated rate.
    /// </summary>
    /// <summary>
    /// Per the user: when the Mob/Boss filter has a specific target selected, the copied line must
    /// lead with that target's name -- otherwise a line pasted into Aion chat carries damage numbers
    /// with no indication of which fight they're from.
    /// </summary>
    internal List<string> BuildDmgChatLine() => BuildDmgChatLine(_h._rows, _h._selectedTargetId is int targetId ? (_h._targetNames.TryGetValue(targetId, out string? n) ? n : _h.MeterRows.ResolveDisplayName(targetId)) : null);
}
