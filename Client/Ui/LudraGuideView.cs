using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AionDPS.Ui;

/// <summary>Where a line of the guide stands in the fight: just done, going on now, still to come.</summary>
public enum GuideKind { Past, Now, Next }

public sealed record GuideEntry(ForecastRowData Row, GuideKind Kind);

/// <summary>
/// The Ludra guide as a widget and an overlay of its own: the lines of what comes next in the boss fight (the same forecast the boss cast bar shows under its casts: the
/// attack, what to do, a countdown or the hit points it is tied to). Outside the fight it is empty: the overlay stays hidden then, the dashboard shows a hint, and the
/// overlay designer shows two sample lines so it can be placed.
/// </summary>
public static class LudraGuideView
{
    /// <summary>Set by the main window: what comes next now (empty = no boss with a guide in this fight).</summary>
    public static Func<IReadOnlyList<GuideEntry>>? Provider { get; set; }

    public const string Id = "ludraguide";

    /// <summary>Five lines made of the guide's own texts, for placing the overlay and for the dashboard picture: one past, the one going on, three to come.</summary>
    public static IReadOnlyList<GuideEntry> Sample(LocalizationManager loc) => new[]
    {
        new GuideEntry(new ForecastRowData(loc["Guide.Ludra.tail.T"], loc["Guide.Ludra.tail.A"], "", null, false), GuideKind.Past),
        new GuideEntry(new ForecastRowData(loc["Guide.Ludra.breath.T"], loc["Guide.Ludra.breath.A"], "", 1.2, false), GuideKind.Now),
        new GuideEntry(new ForecastRowData(loc["Guide.Ludra.sides.T"], loc["Guide.Ludra.sides.A"], "", 6, false), GuideKind.Next),
        new GuideEntry(new ForecastRowData(loc["Guide.Ludra.double-hit.T"], loc["Guide.Ludra.double-hit.A"], "", 11, false), GuideKind.Next),
        new GuideEntry(new ForecastRowData(loc["Guide.Ludra.orbs.T"], loc["Guide.Ludra.orbs.A"], string.Format(loc["Combat.Forecast.AtHp"], 90), null, true), GuideKind.Next),
    };

    public static UIElement Body(IReadOnlyList<GuideEntry> rows, LocalizationManager loc, bool showSample)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        if (rows.Count == 0 && showSample)
        {
            rows = Sample(loc);
        }

        if (rows.Count == 0)
        {
            var hint = new TextBlock { Text = loc["Hub.Dash.LudraGuideIdle"], TextWrapping = TextWrapping.Wrap };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            stack.Children.Add(hint);
            return stack;
        }

        foreach (GuideEntry entry in rows)
        {
            stack.Children.Add(Line(entry, loc));
        }

        return stack;
    }

    /// <summary>One line: the past one dimmed with a tick, the one going on large with a gold frame, "now" and the seconds until it hits, the coming ones with their countdown or hit points.</summary>
    private static UIElement Line(GuideEntry entry, LocalizationManager loc)
    {
        ForecastRowData row = entry.Row;
        bool now = entry.Kind == GuideKind.Now, past = entry.Kind == GuideKind.Past;
        var name = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, Foreground = OverlayPictures.Text, TextTrimming = TextTrimming.CharacterEllipsis }, now ? 15 : 12);
        name.Text = row.Title;
        var action = OverlayPictures.Scaled(new() { Foreground = now ? OverlayPictures.Text : OverlayPictures.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, now ? 11 : 10);
        action.Text = row.Likely ? $"{loc["Combat.Forecast.Likely"]} · {row.Action}" : row.Action;
        string timeText = past ? "✓" : now ? loc["Hub.Dash.LudraGuideNow"] + (row.WholeSeconds is int impact ? " " + TimeText.Seconds(impact) : "") : row.WholeSeconds is int secs ? TimeText.Seconds(secs) : row.Badge;
        var when = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            Foreground = past ? OverlayPictures.Muted : row.Wipe ? OverlayPictures.Red : OverlayPictures.Amber }, now ? 15 : 12);
        when.Text = timeText;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        text.Children.Add(action);
        var line = new DockPanel();
        DockPanel.SetDock(when, Dock.Right);
        line.Children.Add(when);
        line.Children.Add(text);
        return new Border
        {
            Child = line, Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(now ? 8 : 6, now ? 6 : 3, 6, now ? 6 : 3), CornerRadius = new CornerRadius(5),
            Background = OverlayPictures.Panel, BorderThickness = new Thickness(now ? 2 : 1), BorderBrush = now ? OverlayPictures.Amber : row.Wipe && !past ? OverlayPictures.Red : OverlayPictures.PanelBorder,
            Opacity = past ? 0.55 : 0.95,
        };
    }
}
