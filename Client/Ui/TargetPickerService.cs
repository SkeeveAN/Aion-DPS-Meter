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

/// <summary>Moved out of the main window: TargetPicker.</summary>
internal sealed class TargetPickerService
{
    private readonly AppCore _h;

    public TargetPickerService(AppCore host) => _h = host;

    /// <summary>The XAML-declared "All" entry, captured once in the constructor so
    /// ApplyMobBossSearchFilter can keep re-inserting _h SAME instance (preserving its
    /// {local:Loc Main.FilterAllTargets} binding) instead of fabricating a plain-text replacement every
    /// time the list rebuilds.</summary>
    // Replaced with a fresh item on every rebuild of the dropdown (see ApplyMobBossSearchFilter):
    // re-adding the same ComboBoxItem right after Items.Clear() can still have the old logical
    // parent and throws "Das Element besitzt bereits ein logisches übergeordnetes Element".
    internal bool _mobBossFilterNeedsRebuild;

    /// <summary>Per boss: how many resets to full health and the time of the last hit when the Mob/Boss list was last checked (see <see cref="RefreshMobBossFilterItems"/>).</summary>
    internal readonly Dictionary<int, (int Resets, DateTime Last, bool HitAfterReset)> _bossRunProbe = new();

    /// <summary>First and latest hit on each known boss in the current stretch of fighting.</summary>
    internal readonly Dictionary<int, (DateTime First, DateTime Last)> _bossActivity = new();

    internal int? _autoBossId;

    internal DateTime? _autoBossRunStart;

    internal DateTime? _autoBossDeadAt;

    /// <summary>A boss hit _h recently counts as being fought.</summary>
    internal static readonly TimeSpan AutoBossEngaged = TimeSpan.FromSeconds(8);

    /// <summary>A boss nobody has hit for _h long without dying (a wipe, the group left) gives the table back.</summary>
    internal static readonly TimeSpan AutoBossAbandoned = TimeSpan.FromSeconds(30);

    /// <summary>Only the trace test mode sets this: the automatic boss view is off while no window is shown.</summary>
    internal static bool FollowInHeadless;

    /// <summary>The time the automatic boss view measures with; the trace test mode sets the time of the recording.</summary>
    internal static Func<DateTime> ClockNow = () => DateTime.Now;

    /// <summary>Adds any newly-seen DAMAGE targets to the dropdown (never removes - only Clear does
    /// that); "All" is the one entry with no Tag, everything else carries its target object id. Heal
    /// targets are excluded on purpose (a healed party member is no "Mob/Boss"). A non-player target
    /// only gets an entry when it is a boss - one whose NPC id the game announced and the boss catalog
    /// knows (see <see cref="IsKnownBoss"/>); a player target (PVP) always does.</summary>
    internal void RefreshMobBossFilterItems(bool indexed = false)
    {
        var knownIds = _h._mobBossEntries.Select(entry => entry.TargetId).ToHashSet();
        bool added = false;

        // The index has the distinct targets already; the scan is for the views that did not feed it.
        IEnumerable<int> targets = indexed ? _h._index.Targets.ToList() : _h._aggregator.Events.Where(ev => !ev.IsHeal).Select(ev => ev.TargetObjectId).Distinct();
        foreach (int targetId in targets)
        {
            // a monster the game announced as a boss is no player, even when an earlier player once had the same entity id
            bool isPlayerTarget = _h.MeterRows.IsPlayerName(targetId) && !_h.Uploads.IsKnownBoss("", targetId);
            if (knownIds.Contains(targetId))
            {
                continue;
            }

            string name = _h._targetNames.TryGetValue(targetId, out string? n) ? n : _h.MeterRows.ResolveDisplayName(targetId);
            if (!isPlayerTarget && !_h.Uploads.IsKnownBoss(name, targetId))
            {
                continue;
            }

            _h._mobBossEntries.Add((targetId, name, isPlayerTarget));
            added = true;
        }

        // A boss that is fought again keeps its entity: its entries "#1".."#N" are not a new target, so they are rebuilt when its runs change
        // (the group wiped and the boss went back to full health, or a long quiet gap before the next pull). Without it the list kept the
        // old run as the newest and the live view stayed on the old attempt until some other target came along.
        bool runsMoved = false;
        foreach (var entry in _h._mobBossEntries)
        {
            if (entry.IsPlayer || !_bossActivity.TryGetValue(entry.TargetId, out var activity))
            {
                continue;
            }

            IReadOnlyList<DateTime> resets = (_h._source?.Entities as Aion2.Aion2EntityDirectory)?.HitPoints.ResetsOf(entry.TargetId) ?? Array.Empty<DateTime>();
            int resetCount = resets.Count;
            // The boss is back at full health the moment a group wipes, long before the next pull: the list was rebuilt then with one run
            // (the wipe). The retry's first hit comes later and starts the next run ("#2"), which needs its own rebuild.
            bool hitAfterReset = resetCount > 0 && activity.Last > resets[^1];
            if (_bossRunProbe.TryGetValue(entry.TargetId, out var probe)
                && (probe.Resets != resetCount || probe.HitAfterReset != hitAfterReset || (activity.Last - probe.Last).TotalSeconds > AppCore.RunClusterGapSeconds))
            {
                runsMoved = true;
            }

            _bossRunProbe[entry.TargetId] = (resetCount, activity.Last, hitAfterReset);
        }

        if (added || runsMoved || _mobBossFilterNeedsRebuild)
        {
            ApplyMobBossSearchFilter();
            _h.Uploads.RefreshUploadAvailability();
        }
    }

    internal void ApplyMobBossSearchFilter()
    {
        AppCore.MobBossTag? previouslySelected = _h._selectedTargetId is int previousTargetId
            ? new AppCore.MobBossTag(previousTargetId, _h._selectedRunWindowStart, _h._selectedRunWindowEnd)
            : null;
        string search = _h._mobBossSearchBox?.Text ?? "";
        // TextChanged rebuilds Items below, which regenerates the ComboBox's item containers and,
        // as a side effect, steals keyboard focus away from PART_SearchBox back to the ComboBox
        // itself - found from a real report: typing more than one letter required clicking back
        // into the search box after every single character. Caret position is saved too. Restored
        // via BeginInvoke at Input priority, same timing reasoning as DropDownOpened's own focus
        // hand-off a few lines below - the rebuilt containers aren't necessarily focusable yet on
        // _h exact call frame.
        bool searchBoxHadFocus = _h._mobBossSearchBox?.IsFocused ?? false;
        int caretIndex = _h._mobBossSearchBox?.CaretIndex ?? 0;

        // Per the user: a real boss should always sort above trash mobs, by however much combined
        // damage the group actually did to it - not alphabetically, and not by discovery order.
        // Descending by damage puts a boss (tens of thousands of hits) far above a random trash
        // mob (a few hits in passing) without needing any curated "_h is a real boss" list.
        //
        // _mobBossEntries is append-only for the whole session and mixes mob/boss targets with
        // player targets (a PVP fight's TargetObjectId points at another player, not a mob) - per
        // the user, PVE mode's list should only ever offer mobs/bosses, PVP mode's only players.
        // Filtering here (rather than in RefreshMobBossFilterItems) keeps both sets around so
        // switching modes mid-session doesn't lose entries seen while the other mode was active.
        var rows = _h._mobBossEntries
            // what the target was when it was first seen: ids are used again later (another player on a boss's old id must not take the boss off the list)
            .Where(entry => !entry.IsPlayer)
            .SelectMany(entry => _h.MobBossRowsFor(entry.TargetId, ShownNames.Of(entry.Name)))
            .Where(row => search.Length == 0 || row.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(row => row.Damage)
            .ToList();

        try
        {
            _h.MobBossFilter.Items.Clear();
            _h._mobBossAllItem = new ComboBoxItem { Tag = _h._mobBossAllTag };
            if (_h._mobBossAllContentBinding is not null)
            {
                BindingOperations.SetBinding(_h._mobBossAllItem, ContentControl.ContentProperty, _h._mobBossAllContentBinding);
            }
            else
            {
                _h._mobBossAllItem.Content = _h._mobBossAllContent;
            }

            _h.MobBossFilter.Items.Add(_h._mobBossAllItem);
            foreach (var row in rows)
            {
                _h.MobBossFilter.Items.Add(new ComboBoxItem { Content = row.Name, Tag = row.Tag });
            }
        }
        catch (InvalidOperationException)
        {
            // A WPF container hiccup while the dropdown is busy: not worth ending the meter over;
            // the next refresh tick rebuilds the list again.
            _mobBossFilterNeedsRebuild = true;
            return;
        }

        _mobBossFilterNeedsRebuild = false;

        // Only reassign SelectedItem when the previous selection actually survived the filter -
        // per the user, forcing it back to "All" (the first item, whenever nothing survives)
        // on every keystroke was what visibly stole focus from the search box mid-word, jumping
        // the dropdown to its first entry after each letter typed. Leaving SelectedItem alone
        // when nothing matches (WPF already cleared it via Items.Clear() above) means the box
        // simply shows no selection while a search is narrowing the list, instead of fighting the
        // user's typing for keyboard focus.
        var stillPresent = _h.MobBossFilter.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => Equals(item.Tag as AppCore.MobBossTag?, previouslySelected))
            ?? (previouslySelected is { WindowStart: not null } prev
                ? _h.MobBossFilter.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag is AppCore.MobBossTag t && t.TargetId == prev.TargetId && t.WindowStart == prev.WindowStart)
                : null);
        if (stillPresent is not null)
        {
            _h.MobBossFilter.SelectedItem = stillPresent;
        }

        if (searchBoxHadFocus && _h._mobBossSearchBox is not null)
        {
            TextBox searchBox = _h._mobBossSearchBox;
            _h.Dispatcher.BeginInvoke(() =>
            {
                searchBox.Focus();
                searchBox.CaretIndex = Math.Min(caretIndex, searchBox.Text.Length);
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    internal void OnMobBossFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if ((_h.MobBossFilter.SelectedItem as ComboBoxItem)?.Tag is AppCore.MobBossTag tag)
        {
            _h._selectedTargetId = tag.TargetId;
            _h._selectedRunWindowStart = tag.WindowStart;
            _h._selectedRunWindowEnd = tag.WindowEnd;
        }
        else
        {
            _h._selectedTargetId = null;
            _h._selectedRunWindowStart = null;
            _h._selectedRunWindowEnd = null;
        }

        _h.RefreshRows();
    }

    /// <summary>
    /// The "show the current boss automatically" option: everything is recorded all the time, but the
    /// Mob/Boss filter jumps to a boss as soon as it is attacked, stays on it for
    /// <see cref="_autoBossAfterDeath"/> after its death and then returns to "All". Only moves the
    /// filter on those changes, so a target picked by hand in between stays until the next one.
    /// </summary>
    internal void FollowBossAutomatically()
    {
        if (!_h._autoBossView || (AppCore.Headless && !FollowInHeadless) || _h._historyMode || !_h.ViewingLive || _h._source?.Entities is not Aion2.Aion2EntityDirectory directory)
        {
            _autoBossId = null;
            _autoBossDeadAt = null;
            return;
        }

        DateTime now = ClockNow();
        if (_autoBossId is int current)
        {
            bool dead = directory.HitPoints.Latest(current) is { } latest && UploadCoordinator.BossDied(directory, directory.HitPoints, current, latest);
            if (dead)
            {
                _autoBossDeadAt ??= now;
            }

            bool abandoned = !dead && _bossActivity.TryGetValue(current, out var seen) && now - seen.Last >= AutoBossAbandoned;
            if ((dead && now - _autoBossDeadAt >= _h._autoBossAfterDeath) || abandoned)
            {
                if (_h._selectedTargetId == current)
                {
                    _h.MobBossFilter.SelectedItem = _h._mobBossAllItem;
                }

                _autoBossId = null;
                _autoBossDeadAt = null;
            }
        }

        int? engaged = null;
        DateTime engagedAt = DateTime.MinValue;
        foreach ((int bossId, (DateTime _, DateTime last)) in _bossActivity)
        {
            if (now - last > AutoBossEngaged || last <= engagedAt
                || (directory.HitPoints.Latest(bossId) is { } hp && UploadCoordinator.BossDied(directory, directory.HitPoints, bossId, hp)))
            {
                continue;
            }

            engaged = bossId;
            engagedAt = last;
        }

        if (engaged is int boss)
        {
            // The newest entry of that boss (a boss farmed again comes as "#1".."#N"). The list is sorted by damage, so the newest is the one whose
            // run began last, not the last one in the list: a retry that out-damaged the wipe stands before it.
            ComboBoxItem? entry = _h.MobBossFilter.Items.OfType<ComboBoxItem>()
                .Where(item => item.Tag is AppCore.MobBossTag tag && tag.TargetId == boss)
                .MaxBy(item => ((AppCore.MobBossTag)item.Tag).WindowStart ?? DateTime.MinValue);
            DateTime? runStart = (entry?.Tag as AppCore.MobBossTag?)?.WindowStart;
            // A wipe and retry keeps the boss's entity: the retry is a new entry ("#2") of the same boss, and the table starts over on it.
            bool newRun = boss == _autoBossId && entry is not null && runStart != _autoBossRunStart;
            if (entry is not null && (boss != _autoBossId || newRun))
            {
                _autoBossId = boss;
                _autoBossRunStart = runStart;
                _autoBossDeadAt = null;
                if (!ReferenceEquals(_h.MobBossFilter.SelectedItem, entry))
                {
                    _h.MobBossFilter.SelectedItem = entry;
                }
            }
        }
    }
}
