using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AionDPS.Ui;

/// <summary>Where a line of the guide stands in the fight: just done, going on now, still to come.</summary>
public enum GuideKind { Past, Now, Next }

/// <summary>A tile of the 6 x 6 floor of Ludra's Bingo: column 0-5 from west to east, row 0-5 from north to south.</summary>
public sealed record BingoTile(int Col, int Row);

public sealed record GuideEntry(ForecastRowData Row, GuideKind Kind, BingoTile? Tile = null);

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

    /// <summary>One line: the past one dimmed with a tick, the one going on large with a gold frame and "now", the coming ones with their countdown or hit points.</summary>
    private static UIElement Line(GuideEntry entry, LocalizationManager loc)
    {
        ForecastRowData row = entry.Row;
        bool now = entry.Kind == GuideKind.Now, past = entry.Kind == GuideKind.Past;
        var name = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, Foreground = OverlayPictures.Text, TextTrimming = TextTrimming.CharacterEllipsis }, now ? 15 : 12);
        name.Text = row.Title;
        var action = OverlayPictures.Scaled(new() { Foreground = now ? OverlayPictures.Text : OverlayPictures.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, now ? 11 : 10);
        action.Text = row.Action;
        string timeText = past ? "✓" : now ? loc["Hub.Dash.LudraGuideNow"] : row.SecondsLeft is double secs ? secs.ToString("0", System.Globalization.CultureInfo.CurrentCulture) + " s" : row.Badge;
        var when = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            Foreground = past ? OverlayPictures.Muted : row.Wipe ? OverlayPictures.Red : OverlayPictures.Amber }, now ? 15 : 12);
        when.Text = timeText;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        text.Children.Add(action);
        if (now && entry.Tile is { } tile)
        {
            action.TextTrimming = TextTrimming.None;
            action.TextWrapping = TextWrapping.Wrap;
            var safe = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, Foreground = OverlayPictures.Green, Margin = new Thickness(0, 4, 0, 0) }, 15);
            safe.Text = string.Format(loc["Combat.Forecast.BingoSafe"], "ABCDEF"[tile.Col].ToString() + (tile.Row + 1));
            text.Children.Add(safe);
        }

        var line = new DockPanel();
        DockPanel.SetDock(when, Dock.Right);
        line.Children.Add(when);
        if (now && entry.Tile is { } floorTile)
        {
            var floor = BingoFloor(floorTile);
            floor.Margin = new Thickness(8, 4, 0, 0);
            floor.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(floor, Dock.Right);
            line.Children.Add(floor);
        }

        line.Children.Add(text);
        return new Border
        {
            Child = line, Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(now ? 8 : 6, now ? 6 : 3, 6, now ? 6 : 3), CornerRadius = new CornerRadius(5),
            Background = OverlayPictures.Panel, BorderThickness = new Thickness(now ? 2 : 1), BorderBrush = now ? OverlayPictures.Amber : row.Wipe && !past ? OverlayPictures.Red : OverlayPictures.PanelBorder,
            Opacity = past ? 0.55 : 0.95,
        };
    }

    private static readonly Brush TileFill = OverlayPictures.Brush(0x2C, 0x3A, 0x4B), TileBorder = OverlayPictures.Brush(0x3C, 0x4E, 0x64);

    /// <summary>Ludra's Bingo floor: 6 x 6 tiles, north up, Ludra in the middle as a gold dot, the safe tile green.</summary>
    private static FrameworkElement BingoFloor(BingoTile safe)
    {
        const double size = 15;
        var canvas = new Canvas { Width = size * 6, Height = size * 6 };
        for (int row = 0; row < 6; row++)
        {
            for (int col = 0; col < 6; col++)
            {
                bool isSafe = col == safe.Col && row == safe.Row;
                var cell = new Border
                {
                    Width = size - 1, Height = size - 1, Background = isSafe ? OverlayPictures.Green : TileFill,
                    BorderBrush = isSafe ? OverlayPictures.Green : TileBorder, BorderThickness = new Thickness(1),
                };
                Canvas.SetLeft(cell, col * size);
                Canvas.SetTop(cell, row * size);
                canvas.Children.Add(cell);
            }
        }

        var boss = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = OverlayPictures.Amber };
        Canvas.SetLeft(boss, size * 3 - 3);
        Canvas.SetTop(boss, size * 3 - 3);
        canvas.Children.Add(boss);
        return canvas;
    }
}
