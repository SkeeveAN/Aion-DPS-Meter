using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AionDPS.Aion2;

namespace AionDPS.Ui;

/// <summary>One debuff that sits on members of the group: its name and picture, on how many of the <see cref="Total"/> members it sits now and how long the longest one still runs (null: no end).</summary>
public sealed record DebuffSpreadRow(string Name, string? Icon, int Hit, int Total, double? SecondsLeft);

/// <summary>
/// The group's debuffs as a widget and an overlay of its own: for every effect a monster or the room has put on members of the group (a boss mechanic like the one that blocks
/// the regeneration), how many of the group have it ("3 of 6 group members"). Without such an effect it is empty: the overlay stays hidden then, the dashboard shows a hint,
/// and the overlay designer shows a sample line so it can be placed.
/// </summary>
public static class DebuffSpreadView
{
    public const string Id = "debuffspread";

    /// <summary>Set by the main window: the debuffs on the group now (empty = none).</summary>
    public static Func<IReadOnlyList<DebuffSpreadRow>>? Provider { get; set; }

    /// <summary>The debuffs on the members of the group (the local player included), the one that sits on most members first.</summary>
    public static IReadOnlyList<DebuffSpreadRow> Build(Aion2EntityDirectory entities, DateTime now)
    {
        IReadOnlyList<int> members = entities.PartyMemberIds();
        if (members.Count == 0)
        {
            return Array.Empty<DebuffSpreadRow>();
        }

        var bySkill = new Dictionary<int, (string English, string? Icon, HashSet<int> Who, DateTime? Ends)>();
        foreach (int member in members)
        {
            foreach (CombatOverlayData.Debuff d in CombatOverlayData.Debuffs(entities, member, now))
            {
                int key = d.Buff.SkillId;
                if (!bySkill.TryGetValue(key, out var known))
                {
                    known = (d.English, d.Icon, new HashSet<int>(), d.Buff.Ends);
                }

                known.Who.Add(member);
                // the longest end counts; an effect without an end stays without one
                DateTime? ends = known.Who.Count == 1 ? d.Buff.Ends : known.Ends is null || d.Buff.Ends is null ? null : d.Buff.Ends > known.Ends ? d.Buff.Ends : known.Ends;
                bySkill[key] = (known.English, known.Icon, known.Who, ends);
            }
        }

        return bySkill.Values
            .OrderByDescending(v => v.Who.Count)
            .ThenBy(v => v.English, StringComparer.Ordinal)
            .Select(v => new DebuffSpreadRow(Aion2.Protocol.Aion2SkillNames.Display(v.English), v.Icon, v.Who.Count, Math.Max(members.Count, v.Who.Count),
                v.Ends is { } end ? Math.Max(0, (end - now).TotalSeconds) : null))
            .ToList();
    }

    /// <summary>A made-up line for placing the overlay and for the dashboard picture.</summary>
    public static IReadOnlyList<DebuffSpreadRow> Sample(LocalizationManager loc) => new[] { new DebuffSpreadRow(loc["Hub.Dash.DebuffSpreadSample"], null, 3, 6, 12) };

    public static UIElement Body(IReadOnlyList<DebuffSpreadRow> rows, LocalizationManager loc, bool showSample)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        if (rows.Count == 0 && showSample)
        {
            rows = Sample(loc);
        }

        if (rows.Count == 0)
        {
            var hint = new TextBlock { Text = loc["Hub.Dash.DebuffSpreadIdle"], TextWrapping = TextWrapping.Wrap };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            stack.Children.Add(hint);
            return stack;
        }

        foreach (DebuffSpreadRow row in rows)
        {
            stack.Children.Add(Line(row, loc));
        }

        return stack;
    }

    /// <summary>One line: the picture, the name with "x of y group members" below it, and the number of members large on the right (red when it is the whole group).</summary>
    private static UIElement Line(DebuffSpreadRow row, LocalizationManager loc)
    {
        var name = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, Foreground = OverlayPictures.Text, TextTrimming = TextTrimming.CharacterEllipsis }, 13);
        name.Text = row.Name;
        string left = row.SecondsLeft is double secs ? " · " + TimeText.Seconds(secs.ToString("0", System.Globalization.CultureInfo.CurrentCulture)) : "";
        var detail = OverlayPictures.Scaled(new() { Foreground = OverlayPictures.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, 11);
        detail.Text = string.Format(loc["Hub.Dash.DebuffSpreadCount"], row.Hit, row.Total) + left;
        var count = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            Foreground = row.Hit >= row.Total ? OverlayPictures.Red : OverlayPictures.Amber }, 15);
        count.Text = row.Hit.ToString(System.Globalization.CultureInfo.CurrentCulture);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        text.Children.Add(detail);
        var line = new DockPanel();
        if (OverlayPictures.Load(row.Icon) is { } icon)
        {
            var image = new Image { Source = icon, Width = 28, Height = 28, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(image, Dock.Left);
            line.Children.Add(image);
        }

        DockPanel.SetDock(count, Dock.Right);
        line.Children.Add(count);
        line.Children.Add(text);
        return new Border
        {
            Child = line, Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(6, 4, 6, 4), CornerRadius = new CornerRadius(5), Background = OverlayPictures.Panel,
            BorderThickness = new Thickness(1), BorderBrush = row.Hit >= row.Total ? OverlayPictures.Red : OverlayPictures.PanelBorder, Opacity = 0.95,
        };
    }
}

/// <summary>One debuff on the own character: name, picture, the seconds it still runs and the whole time it runs (null: no end).</summary>
public sealed record DebuffSelfRow(string Name, string? Icon, double? SecondsLeft, double? TotalSeconds);

/// <summary>
/// The debuffs on the own character (stun, a slow, a blocked regeneration ...) as a widget and an overlay of its own, large like the game's own alert: the picture,
/// the name, the seconds that are left and a bar that runs down. Empty without a debuff: the overlay stays hidden then, the designer shows a sample.
/// </summary>
public static class DebuffSelfView
{
    public const string Id = "debuffself";

    /// <summary>Set by the main window: the debuffs on the own character now (empty = none).</summary>
    public static Func<IReadOnlyList<DebuffSelfRow>>? Provider { get; set; }

    /// <summary>The own debuffs, the one that ends first on top; the ones without an end last. At most four.</summary>
    public static IReadOnlyList<DebuffSelfRow> Build(Aion2EntityDirectory entities, DateTime now)
    {
        int self = entities.LocalPlayerId;
        if (self < 0)
        {
            return Array.Empty<DebuffSelfRow>();
        }

        return CombatOverlayData.Debuffs(entities, self, now)
            .GroupBy(d => d.Buff.SkillId)
            .Select(g => g.OrderByDescending(d => d.Buff.Ends ?? DateTime.MaxValue).First())
            .OrderBy(d => d.Buff.Ends ?? DateTime.MaxValue)
            .Take(4)
            .Select(d => new DebuffSelfRow(Aion2.Protocol.Aion2SkillNames.Display(d.English), d.Icon,
                d.Buff.Ends is { } end ? Math.Max(0, (end - now).TotalSeconds) : null,
                d.Buff.Ends is { } e2 ? Math.Max(0.1, (e2 - d.Buff.At).TotalSeconds) : null))
            .ToList();
    }

    public static IReadOnlyList<DebuffSelfRow> Sample(LocalizationManager loc) => new[] { new DebuffSelfRow(loc["Hub.Dash.DebuffSelfSample"], null, 0.7, 2) };

    public static UIElement Body(IReadOnlyList<DebuffSelfRow> rows, LocalizationManager loc, bool showSample)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        if (rows.Count == 0 && showSample)
        {
            rows = Sample(loc);
        }

        if (rows.Count == 0)
        {
            var hint = new TextBlock { Text = loc["Hub.Dash.DebuffSelfIdle"], TextWrapping = TextWrapping.Wrap };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            stack.Children.Add(hint);
            return stack;
        }

        foreach (DebuffSelfRow row in rows)
        {
            stack.Children.Add(Line(row, loc));
        }

        return stack;
    }

    private static UIElement Line(DebuffSelfRow row, LocalizationManager loc)
    {
        var name = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, Foreground = OverlayPictures.Amber, TextTrimming = TextTrimming.CharacterEllipsis }, 15);
        name.Text = row.Name;
        var detail = OverlayPictures.Scaled(new() { Foreground = OverlayPictures.Text, TextTrimming = TextTrimming.CharacterEllipsis }, 13);
        detail.Text = row.SecondsLeft is double secs ? string.Format(loc["Hub.Dash.DebuffSelfSeconds"], secs.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)) : "∞";
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        text.Children.Add(detail);
        var line = new DockPanel();
        if (OverlayPictures.Load(row.Icon) is { } icon)
        {
            var image = new Image { Source = icon, Width = 44, Height = 44, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(image, Dock.Left);
            line.Children.Add(image);
        }

        line.Children.Add(text);
        // the bar runs down with the time that is left
        double part = row.SecondsLeft is double left && row.TotalSeconds is double total ? Math.Clamp(left / total, 0, 1) : 1;
        var bar = new Grid { Height = 3, Margin = new Thickness(0, 5, 0, 0), Background = OverlayPictures.Track };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
        var fill = new Border { Background = OverlayPictures.Red };
        Grid.SetColumn(fill, 0);
        bar.Children.Add(fill);
        var both = new StackPanel();
        both.Children.Add(line);
        both.Children.Add(bar);
        return new Border
        {
            Child = both, Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(8, 6, 8, 6), CornerRadius = new CornerRadius(5), Background = OverlayPictures.Panel,
            BorderThickness = new Thickness(1), BorderBrush = OverlayPictures.PanelBorder, Opacity = 0.95,
        };
    }
}
