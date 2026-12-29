using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>
/// The building blocks of the main window's look: line symbols drawn for this program (24 x 24, one stroke), cards without a frame, tiles, bars, pills and the number
/// font. All colours are theme tokens (<see cref="ThemeManager"/>), so every design and the player's own colours work.
/// </summary>
internal static class HubLook
{
    /// <summary>The font of the big numbers (part of Windows since 10); without it the normal one.</summary>
    internal static readonly FontFamily Numbers = new("Bahnschrift, Segoe UI");

    internal const double CardRadius = 12, Gap = 14, CardGap = 12;

    // ───────────────────────────── symbols ─────────────────────────────

    private static readonly Dictionary<string, string> Paths = new()
    {
        ["home"] = "M3,11 L12,3 L21,11 M5,9.5 V20 H19 V9.5",
        ["swords"] = "M4,4 L17,17 M20,4 L7,17 M13.5,20 L20,13.5 M10.5,20 L4,13.5 M17.5,17.500 L20.5,20.5 M6.5,17.5 L3.5,20.5",
        ["face"] = "M12,3 A9,9 0 1 0 12.01,3 Z M8,14 C10,17 14,17 16,14 M9,9 V9.6 M15,9 V9.6",
        ["gear"] = "M10.05,4.96 L10.38,2.54 L13.62,2.54 L13.95,4.96 L15.6,5.65 L17.54,4.16 L19.84,6.46 L18.35,8.4 L19.04,10.05 L21.46,10.38 L21.46,13.62 L19.04,13.95 L18.35,15.6 L19.84,17.54 L17.54,19.84 L15.6,18.35 L13.95,19.04 L13.62,21.46 L10.38,21.46 L10.05,19.04 L8.4,18.35 L6.46,19.84 L4.16,17.54 L5.65,15.6 L4.96,13.95 L2.54,13.62 L2.54,10.38 L4.96,10.05 L5.65,8.4 L4.16,6.46 L6.46,4.16 L8.4,5.65 Z M12,8.8 A3.2,3.2 0 1 0 12.01,8.8 Z",
        ["star"] = "M12,3 L14.7,8.8 L21,9.5 L16.3,13.8 L17.6,20 L12,16.9 L6.4,20 L7.7,13.8 L3,9.5 L9.3,8.8 Z",
        ["up"] = "M12,20 V5 M6,11 L12,5 L18,11",
        ["down"] = "M12,4 V17 M6,12 L12,18 L18,12 M5,21 H19",
        ["mail"] = "M3,6 H21 V18 H3 Z M3,7 L12,14 L21,7",
        ["frame"] = "M4,4 H20 V20 H4 Z M9,9 H15 V15 H9 Z",
        ["sound"] = "M4,9 V15 H8 L13,19 V5 L8,9 Z M16,9 C17.5,10.5 17.5,13.5 16,15 M19,6 C22,9 22,15 19,18",
        ["chat"] = "M4,5 H20 V16 H9 L4,20 Z",
        ["reload"] = "M20,11 A8,8 0 1 0 18,17 M20,4 V11 H13",
        ["pop"] = "M4,8 H16 V20 H4 Z M9,4 H20 V15",
        ["overlay"] = "M4,5 H20 V19 H4 Z M12,5 V19",
        ["link"] = "M7,17 L17,7 M9,7 H17 V15",
        ["check"] = "M5,13 L9,17 L19,7",
        ["lock"] = "M6,11 H18 V20 H6 Z M8,11 V8 A4,4 0 0 1 16,8 V11",
        ["burger"] = "M4,6 H20 M4,12 H20 M4,18 H20",
        ["plus"] = "M12,5 V19 M5,12 H19",
        ["close"] = "M6,6 L18,18 M18,6 L6,18",
        ["pencil"] = "M4,20 V16 L15.5,4.5 L19.5,8.5 L8,20 Z M12.8,7.2 L16.8,11.2",
        ["eye"] = "M2,12 C5,7 8,5 12,5 C16,5 19,7 22,12 C19,17 16,19 12,19 C8,19 5,17 2,12 Z M9,12 A3,3 0 1 1 15,12 A3,3 0 1 1 9,12",
        ["eyeoff"] = "M2,12 C5,7 8,5 12,5 C16,5 19,7 22,12 C19,17 16,19 12,19 C8,19 5,17 2,12 Z M9,12 A3,3 0 1 1 15,12 A3,3 0 1 1 9,12 M4,4 L20,20",
        ["chevron"] = "M8,10 L12,14 L16,10",
        ["bolt"] = "M13,3 L5,14 H11 L10,21 L19,9.5 H13 Z",
        ["sheet"] = "M5,4 H19 V20 H5 Z M8.5,9 H15.5 M8.5,12.5 H15.5 M8.5,16 H12.5",
        ["compare"] = "M4,8 H19 M15,4 L19,8 L15,12 M20,16 H5 M9,12 L5,16 L9,20",
        ["play"] = "M7,4.5 L19,12 L7,19.5 Z",
        ["target"] = "M12,3 A9,9 0 1 0 12.01,3 Z M12,8 A4,4 0 1 0 12.01,8 Z M12,11.8 V12.2",
        ["coin"] = "M12,3 A9,9 0 1 0 12.01,3 Z M9,8 V16 M15,8 L10,12 L15,16",
        ["hammer"] = "M14,4 L20,10 L17,13 L11,7 Z M12.5,8.5 L4,17 L7,20 L15.5,11.5",
        ["crown"] = "M4,19 H20 M4.4,15.5 L3,6.5 L8,10.5 L12,4.5 L16,10.5 L21,6.5 L19.6,15.5 Z",
        ["sigma"] = "M18,5 H6 L13,12 L6,19 H18",
        ["todo"] = "M4,4 H20 V20 H4 Z M8,12 L11,15 L16,9",
        ["clock"] = "M12,3 A9,9 0 1 0 12.01,3 Z M12,7 V12 L15.5,14",
        ["calendar"] = "M4,6 H20 V20 H4 Z M4,10.5 H20 M8.5,3.5 V7.5 M15.5,3.5 V7.5",
        ["sliders"] = "M4,7 H20 M4,17 H20 M9,4.3 V9.7 M15,14.3 V19.7",
        ["calc"] = "M6,3.500 H18 V20.5 H6 Z M9,7.5 H15 M9,12 V12.1 M12,12 V12.1 M15,12 V12.1 M9,16 V16.1 M12,16 V16.1 M15,16 V16.1",
        ["keys"] = "M3,7 H21 V17 H3 Z M7,10.5 V10.6 M10.4,10.5 V10.6 M13.7,10.5 V10.6 M17,10.5 V10.6 M8,14 H16",
        ["brush"] = "M20,4 L11.5,12.5 M9.5,13 C6.5,13 6.5,16.5 3.5,19 C7.5,20.5 12,19 12,15.5 A2.500,2.5 0 0 0 9.500,13 Z",
        ["gem"] = "M7,4.5 H17 L21,9.5 L12,20 L3,9.5 Z M3,9.5 H21 M9,9.5 L12,20 L15,9.5",
        ["pin"] = "M12,21 C8,16 5.5,13 5.5,10 A6.5,6.5 0 0 1 18.5,10 C18.5,13 16,16 12,21 Z M12,7.7 A2.3,2.3 0 1 0 12.01,7.7 Z",
        ["flag"] = "M6,21 V4 M6,5 H18.5 L15.500,9 L18.5,13 H6",
        ["shield"] = "M12,3 L19.5,6 V11.5 C19.5,16 16.5,19 12,21 C7.5,19 4.5,16 4.5,11.5 V6 Z",
        ["spark"] = "M12,3.5 L14,10 L20.5,12 L14,14 L12,20.5 L10,14 L3.5,12 L10,10 Z",
        ["radio"] = "M12,10.3 A1.7,1.7 0 1 0 12.01,10.3 Z M8.2,15.8 A5.4,5.4 0 0 1 8.2,8.2 M15.8,8.2 A5.4,5.4 0 0 1 15.8,15.8 M5.3,18.7 A9.5,9.5 0 0 1 5.3,5.3 M18.7,5.3 A9.5,9.5 0 0 1 18.7,18.7",
        ["traffic"] = "M8,20 V5 M4,9 L8,5 L12,9 M16,4 V19 M12,15 L16,19 L20,15",
        ["arrow"] = "M3,12 H21 M15,6 L21,12 L15,18",
        ["dots"] = "M5,12 V12.1 M12,12 V12.1 M19,12 V12.1",
        ["grid"] = "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z",
        ["paw"] = "M12,13 C9,13 7,15.5 7,17.5 C7,19.5 8.5,20 12,20 C15.5,20 17,19.5 17,17.5 C17,15.5 15,13 12,13 Z M6,9 V10 M18,9 V10 M10,5 V7 M14,5 V7",
        ["card"] = "M7,3 H17 V21 H7 Z M10,8 H14 M10,12 H14",
        ["next"] = "M9,6 L15,12 L9,18",
        ["back"] = "M15,6 L9,12 L15,18",
        ["last"] = "M5.5,6 L11.5,12 L5.5,18 M12.5,6 L18.5,12 L12.5,18",
        ["first"] = "M18.5,6 L12.5,12 L18.5,18 M11.5,6 L5.5,12 L11.5,18",
        ["load"] = "M12,17 V4 M6,9 L12,3 L18,9 M5,21 H19",
        ["skull"] = "M12,3 C7.2,3 4,6.3 4,10.6 C4,13.3 5.3,15.2 7.3,16.3 V19.6 C7.3,20.4 7.9,21 8.7,21 H15.3 C16.1,21 16.7,20.4 16.7,19.6 V16.3 C18.7,15.2 20,13.3 20,10.6 C20,6.3 16.8,3 12,3 Z M8.8,9.9 A1.3,1.3 0 1 0 8.81,9.9 Z M15.2,9.9 A1.3,1.3 0 1 0 15.21,9.9 Z M10.3,20.7 V18.4 M13.7,20.7 V18.4",
        ["search"] = "M10.5,4 A6.5,6.5 0 1 0 10.51,4 Z M15.3,15.3 L20.5,20.5",
        ["zoom"] = "M10.5,4 A6.5,6.5 0 1 0 10.51,4 Z M15.3,15.3 L20.5,20.5 M7.5,10.5 H13.5 M10.5,7.5 V13.5",
        ["zoomout"] = "M10.5,4 A6.5,6.5 0 1 0 10.51,4 Z M15.3,15.3 L20.5,20.5 M7.5,10.5 H13.5",
        ["folder"] = "M3,6 H9 L11,8.5 H21 V19 H3 Z",
        ["heart"] = "M12,20 C5,15 3,11.5 3,8.7 C3,6 5,4.3 7.3,4.3 C9.3,4.3 11,5.5 12,7.3 C13,5.5 14.7,4.3 16.7,4.3 C19,4.3 21,6 21,8.7 C21,11.5 19,15 12,20 Z",
        ["users"] = "M9,5 A3.2,3.2 0 1 0 9.01,5 Z M3,19 C3,15.5 5.5,13.5 9,13.5 C12.5,13.5 15,15.5 15,19 M16,5.3 A3,3 0 0 1 16,11 M17,13.7 C19.5,14.2 21,16 21,19",
        ["bin"] = "M5,7 H19 M9.5,7 V4.5 H14.5 V7 M7,7 L8,20 H16 L17,7",
        ["flame"] = "M12,3 C13,7 18,9 18,14.5 A6,6 0 0 1 6,14.5 C6,12 7.5,10.5 8.5,9 C9.5,10.5 10,11 10.5,11 C11.5,9 11,6 12,3 Z",
        ["backhit"] = "M4,12 H15 M11,8 L15,12 L11,16 M19.5,5 V19",
        ["pause"] = "M8,5 V19 M16,5 V19",
    };

    private static readonly Dictionary<string, Geometry> Shapes = new();

    internal static bool HasIcon(string name) => Paths.ContainsKey(name);

    private static Geometry Shape(string name)
    {
        if (!Shapes.TryGetValue(name, out Geometry? shape))
        {
            shape = Geometry.Parse(Paths[name]);
            shape.Freeze();
            Shapes[name] = shape;
        }

        return shape;
    }

    /// <summary>A line symbol. Without a colour of its own it is drawn in the text colour of the place it stands in, so it follows a button's hover and chosen state.</summary>
    internal static Path Icon(string name, double size = 18, string? brush = null, double stroke = 1.7)
    {
        var path = new Path
        {
            Data = Shape(name), Width = 24, Height = 24, Stretch = Stretch.None, StrokeThickness = stroke, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            LayoutTransform = new ScaleTransform(size / 24, size / 24), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        if (brush is not null)
        {
            path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brush);
        }
        else
        {
            path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, FollowText());
        }

        return path;
    }

    /// <summary>The text colour of the place an element stands in (inherited down to it).</summary>
    internal static Binding FollowText() => new() { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self };

    /// <summary>A small symbol to click in the head of a card: dim, brighter under the mouse; <paramref name="on"/> keeps it in the accent colour.</summary>
    internal static Border HeadIcon(string name, string tip, Action click, bool on = false, double size = 15)
    {
        Path icon = Icon(name, size, on ? "Brush.Accent" : "Brush.IconDim", 1.8);
        var button = new Border { Background = Brushes.Transparent, Padding = new Thickness(5, 3, 5, 3), Cursor = Cursors.Hand, Child = icon, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
        button.MouseEnter += (_, _) => icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, button.Tag is true ? "Brush.Accent" : "Brush.Text");
        button.MouseLeave += (_, _) => icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, button.Tag is true ? "Brush.Accent" : "Brush.IconDim");
        button.Tag = on;
        // the press ends here: in the head of a widget it would start to move the widget
        button.MouseLeftButtonDown += (_, e) => e.Handled = true;
        button.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return button;
    }

    /// <summary>Marks a <see cref="HeadIcon"/> as on (accent colour) or off.</summary>
    internal static void SetOn(Border headIcon, bool on)
    {
        headIcon.Tag = on;
        ((Path)headIcon.Child).SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, on ? "Brush.Accent" : headIcon.IsMouseOver ? "Brush.Text" : "Brush.IconDim");
    }

    // ───────────────────────────── cards, tiles, pills, bars ─────────────────────────────

    /// <summary>The ground of a card: the panel colour, round corners and a hairline of light along its top.</summary>
    internal static Border Card(UIElement? child = null, Thickness? padding = null)
    {
        var card = new Border { CornerRadius = new CornerRadius(CardRadius), Padding = padding ?? new Thickness(18, 14, 18, 14), Child = child };
        card.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Brush.CardEdge");
        card.SetResourceReference(Border.BorderThicknessProperty, "Thickness.CardEdge");
        return card;
    }

    internal static TextBlock Text(string text, string brush = "Brush.Text", double size = 14, bool bold = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    /// <summary>A number in the number font.</summary>
    internal static TextBlock Number(string text, double size, string brush = "Brush.Accent")
    {
        TextBlock block = Text(text, brush, size);
        block.FontFamily = Numbers;
        block.FontWeight = FontWeights.Bold;
        block.LineHeight = Math.Round(size * 1.1);
        block.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        return block;
    }

    /// <summary>The title of a card with an optional second, quiet part ("Checklist  Aahz").</summary>
    internal static StackPanel Heading(string title, string? sub = null, double size = 15)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Text(title, "Brush.Text", size, true));
        if (sub is not null)
        {
            TextBlock second = Text(sub, "Brush.TextMuted", 12.5);
            second.Margin = new Thickness(10, 1, 0, 0);
            row.Children.Add(second);
        }

        return row;
    }

    /// <summary>The tile of one figure: a quiet name over a big number, on a soft gradient; <paramref name="below"/> stands under the number.</summary>
    internal static Border Tile(string name, UIElement value, UIElement? below = null, Thickness? padding = null)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(Text(name, "Brush.TextMuted", 13));
        stack.Children.Add(value);
        if (below is not null)
        {
            stack.Children.Add(below);
        }

        var tile = new Border { CornerRadius = new CornerRadius(10), Padding = padding ?? new Thickness(16, 7, 16, 9), Child = stack };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.Tile");
        return tile;
    }

    /// <summary>A bar over the whole width: the filled part on a dark track (or one of its own colour).</summary>
    internal static Grid Bar(double share, string brush = "Brush.Accent", double height = 5, Brush? track = null)
    {
        share = double.IsNaN(share) ? 0 : Math.Clamp(share, 0, 1);
        var grid = new Grid { Height = height };
        var ground = new Border { CornerRadius = new CornerRadius(height / 2), Background = track };
        if (track is null)
        {
            ground.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        }

        grid.Children.Add(ground);
        if (share > 0)
        {
            var part = new Grid();
            part.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star), MinWidth = height });
            part.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
            var fill = new Border { CornerRadius = new CornerRadius(height / 2) };
            fill.SetResourceReference(Border.BackgroundProperty, brush);
            part.Children.Add(fill);
            grid.Children.Add(part);
        }

        return grid;
    }

    /// <summary>A pill in one colour: the words on a faint layer of it.</summary>
    internal static Grid Pill(string text, string brush, string? icon = null, double size = 12.5, double minWidth = 0, double height = 23, string? ground = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
        if (icon is not null)
        {
            Path symbol = Icon(icon, 14, brush, 2.6);
            symbol.Margin = new Thickness(0, 0, text.Length > 0 ? 4 : 0, 0);
            row.Children.Add(symbol);
        }

        if (text.Length > 0)
        {
            row.Children.Add(Text(text, brush, size, true));
        }

        return OnTint(row, ground ?? brush, height / 2, minWidth, height);
    }

    /// <summary>Puts an element on a faint layer of a colour.</summary>
    internal static Grid OnTint(UIElement child, string brush, double radius, double minWidth = 0, double height = double.NaN, double strength = 0.13)
    {
        var tint = new Border { CornerRadius = new CornerRadius(radius), Opacity = strength };
        tint.SetResourceReference(Border.BackgroundProperty, brush);
        var grid = new Grid { MinWidth = minWidth, Height = height, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        grid.Children.Add(tint);
        grid.Children.Add(child);
        return grid;
    }

    /// <summary>The thin line between two rows.</summary>
    internal static Border RowLine()
    {
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top };
        line.SetResourceReference(Border.BackgroundProperty, "Brush.RowLine");
        return line;
    }

    /// <summary>A row of a card: a line above it, the name on the left, the value on the right.</summary>
    internal static Grid Row(UIElement left, UIElement right, double pad = 6, bool line = true)
    {
        var grid = new Grid { Background = Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (line)
        {
            Border above = RowLine();
            Grid.SetColumnSpan(above, 2);
            grid.Children.Add(above);
        }

        if (left is FrameworkElement l)
        {
            l.Margin = new Thickness(0, pad, 0, pad);
        }

        if (right is FrameworkElement r)
        {
            r.Margin = new Thickness(12, pad, 0, pad);
            r.VerticalAlignment = VerticalAlignment.Center;
        }

        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    // ───────────────────────────── colours, columns, chips ─────────────────────────────

    internal static Color Tone(string key) => ((SolidColorBrush)ThemeManager.Resolve(key, Colors.Gray)).Color;

    internal static Brush Solid(Color c) => Fixed(new SolidColorBrush(c));

    internal static Brush Alpha(Color c, byte a) => Solid(Color.FromArgb(a, c.R, c.G, c.B));

    internal static Brush Fixed(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>A colour of the theme as writing on a card: light or dark enough to be read there.</summary>
    internal static Brush Ink(string key) => Solid(ThemeManager.Readable(Tone(key)));

    /// <summary>The colour of "how good": green, yellow or red.</summary>
    internal static string GoalTone(double percent, double middle = 45) => Math.Round(percent) is var shown && shown >= 80 ? "Brush.Heal" : shown >= middle ? "Brush.Warning" : "Brush.Danger";

    /// <summary>A grid with these columns: a width, 0 for as wide as needed, a negative number for a share of the room that is left.</summary>
    internal static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (double width in widths)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width > 0 ? new GridLength(width) : width < 0 ? new GridLength(-width, GridUnitType.Star) : GridLength.Auto });
        }

        return grid;
    }

    internal static void Put(Grid grid, UIElement element, int column)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    /// <summary>Cards one below the other; the one with the number <paramref name="fill"/> takes the room that is left.</summary>
    internal static Grid Below(int fill, params FrameworkElement[] cards)
    {
        var grid = new Grid();
        for (int i = 0; i < cards.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = i == fill ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            cards[i].Margin = new Thickness(0, i == 0 ? 0 : CardGap, 0, 0);
            Grid.SetRow(cards[i], i);
            grid.Children.Add(cards[i]);
        }

        return grid;
    }

    /// <summary>Cards side by side with these shares of the width.</summary>
    internal static Grid Beside(double[] shares, params FrameworkElement[] cards)
    {
        Grid grid = Columns(shares.SelectMany((s, i) => i == 0 ? new[] { -s } : new[] { CardGap, -s }).ToArray());
        for (int i = 0; i < cards.Length; i++)
        {
            Put(grid, cards[i], i * 2);
        }

        return grid;
    }

    /// <summary>The colon, the comma and the full stop as the language writes them.</summary>
    internal static (string Colon, string Comma, string Stop) Marks => LocalizationManager.Instance.Language switch { "fr" => (" : ", ", ", "."), "zh" or "zh-TW" => ("：", "，", "。"), "ja" => ("：", "、", "。"), _ => (": ", ", ", ".") };

    /// <summary>A name to choose from in a row of them (the characters, the kinds of bosses with how many there are); the chosen one is filled.</summary>
    internal static PlainButton NameChip(string name, bool on, Action click, string? count = null)
    {
        string ink = on ? "Brush.OnAccent" : "Brush.TextSubtle";
        var words = new StackPanel { Orientation = Orientation.Horizontal, Children = { Text(name, ink, 13.5, true) } };
        if (count is not null)
        {
            TextBlock number = Text(count, ink, 12);
            number.Opacity = 0.7;
            number.Margin = new Thickness(6, 1, 0, 0);
            words.Children.Add(number);
        }

        var frame = new Border { Height = 30, CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 0, 13, 1), Background = on ? Solid(Tone("Brush.Accent")) : Brushes.Transparent, Child = words };
        var chip = new PlainButton(frame, name, click) { Margin = new Thickness(0, 0, 4, 0) };
        if (!on)
        {
            chip.MouseEnter += (_, _) => frame.Background = Solid(Tone("Brush.Control"));
            chip.MouseLeave += (_, _) => frame.Background = Brushes.Transparent;
        }

        return chip;
    }

    /// <summary>A switch between a few things of which one is on.</summary>
    internal static Border Switch(IEnumerable<(string Name, bool On, Action Click, string? Tip)> choices, double size = 12)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach ((string name, bool on, Action click, string? tip) in choices)
        {
            var pill = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(size - 2, 3, size - 2, 3), Background = Brushes.Transparent, Child = Text(name, on ? "Brush.OnAccent" : "Brush.TextSubtle", size, on) };
            if (on)
            {
                pill.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
            }

            row.Children.Add(new PlainButton(pill, name, click) { ToolTip = tip });
        }

        var ground = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = row };
        ground.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        return ground;
    }

    /// <summary>Whether a tooltip is open under the pointer: drawing the page again would close it while it is being read.</summary>
    internal static bool TooltipOpen()
    {
        DependencyObject? at = Mouse.DirectlyOver as DependencyObject;
        while (at is not null && !ToolTipService.GetIsOpen(at))
        {
            at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);
        }

        return at is not null;
    }

    // ───────────────────────────── pictures of the game ─────────────────────────────

    /// <summary>A picture in a square with round corners; without the picture the square stays empty.</summary>
    internal static RoundedBox PictureBox(string? path, double size, double radius)
    {
        var box = new RoundedBox { Width = size, Height = size, CornerRadius = new CornerRadius(radius), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        if (OverlayPictures.Load(path) is { } image)
        {
            var picture = new Image { Source = image };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            box.Child = picture;
        }
        else
        {
            box.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        }

        return box;
    }

    internal static RoundedBox SkillPicture(int skillId, double size, double radius) => PictureBox(Aion2SkillIcons.PathFor(skillId), size, radius);

    /// <summary>The picture of an item on a ground in the colour of its grade; <paramref name="ring"/> marks it.</summary>
    internal static RoundedBox ItemPicture(int itemId, Color grade, double size, double radius, double opacity = 1, Color? ring = null)
    {
        var ground = new RadialGradientBrush { GradientOrigin = new Point(0.3, 0.25), Center = new Point(0.3, 0.25), RadiusX = 1, RadiusY = 1 };
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(Color.FromRgb(0x20, 0x17, 0x0A), grade, 0.55), 0));
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(Color.FromRgb(0x0C, 0x0A, 0x08), grade, 0.22), 1));
        RoundedBox box = PictureBox(Aion2Artwork.ItemIconPath(itemId), size, radius);
        box.Background = Fixed(ground);
        box.BorderBrush = ring is { } mark ? Solid(mark) : Alpha(grade, 0xA6);
        box.BorderThickness = new Thickness(ring is null ? 1 : 2);
        box.Opacity = opacity;
        return box;
    }

    /// <summary>A word to click in the accent colour ("To the checklist ›").</summary>
    internal static TextBlock Link(string text, Action click)
    {
        TextBlock link = Text(text, "Brush.Accent", 14, true);
        link.Cursor = Cursors.Hand;
        link.HorizontalAlignment = HorizontalAlignment.Left;
        link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
        link.MouseLeave += (_, _) => link.TextDecorations = null;
        link.MouseLeftButtonUp += (_, _) => click();
        return link;
    }
}

/// <summary>Something to click that looks only like what stands in it. Unlike a border with a mouse handler it is reached with the keyboard too and has a name for screen readers.</summary>
internal sealed class PlainButton : Button
{
    private static readonly ControlTemplate Bare = new(typeof(PlainButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    public PlainButton(UIElement content, string name, Action click)
    {
        Template = Bare;
        Content = content;
        Cursor = Cursors.Hand;
        System.Windows.Automation.AutomationProperties.SetName(this, name);
        Click += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, this)) // a click goes on to what lies around: a boss, the star or the menu in a line of the list would open the whole stay of the line as well
            {
                click();
            }
        };
    }
}

/// <summary>Words that get a little smaller where their place is too narrow, instead of losing their end. Below four fifths of their size (or the part given) they do end in an ellipsis.</summary>
internal sealed class Fitted : Viewbox
{
    /// <summary>How small the words may get.</summary>
    public const double Least = 0.8;

    private readonly double _least;

    public Fitted(TextBlock words, double least = Least)
    {
        _least = least;
        StretchDirection = StretchDirection.DownOnly;
        HorizontalAlignment = words.HorizontalAlignment == HorizontalAlignment.Stretch ? HorizontalAlignment.Left : words.HorizontalAlignment;
        VerticalAlignment = words.VerticalAlignment;
        Child = words;
    }

    protected override Size MeasureOverride(Size room)
    {
        ((TextBlock)Child).MaxWidth = room.Width / _least;
        return base.MeasureOverride(room);
    }
}

/// <summary>A border that also cuts what stands in it to its round corners (a picture, the bar behind a row).</summary>
public sealed class RoundedBox : Border
{
    protected override Geometry GetLayoutClip(Size layoutSlotSize) => new RectangleGeometry(new Rect(RenderSize), CornerRadius.TopLeft, CornerRadius.TopLeft);
}

/// <summary>A list that scrolls when it is longer than its card. While it fits, the mouse wheel belongs to the page around it.</summary>
internal sealed class QuietScroll : ScrollViewer
{
    private readonly double _edge;

    /// <param name="edge">The free margin beside it: the bar stands there, so that what it scrolls keeps its width.</param>
    public QuietScroll(UIElement? content = null, double edge = 0)
    {
        _edge = edge;
        Margin = new Thickness(0, 0, -edge, 0);
        Padding = new Thickness(0, 0, edge, 0);
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        Content = content;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        SetValue(FitRows.RoomProperty, constraint.Height);
        return base.MeasureOverride(constraint);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ComputedVerticalScrollBarVisibilityProperty)
        {
            Padding = new Thickness(0, 0, e.NewValue is not Visibility.Visible ? _edge : _edge > 0 ? 2 : 8, 0); // a little room before the bar
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (ScrollableHeight > 0)
        {
            base.OnMouseWheel(e);
        }
    }

    /// <summary>Shows a freshly drawn body in its place: a list that scrolls keeps its bar and its position, only what stands in it is exchanged.</summary>
    internal static void Put(Border place, UIElement drawn)
    {
        if (drawn is QuietScroll fresh && place.Child is QuietScroll shown)
        {
            object content = fresh.Content;
            fresh.Content = null;
            shown.Content = content;
        }
        else
        {
            place.Child = drawn;
        }
    }
}

/// <summary>A table on a card: before the card has to scroll, its rows get a little lower. The first <see cref="Head"/> children (tiles, headings) keep their height.</summary>
internal sealed class FitRows : Panel
{
    /// <summary>The height a <see cref="QuietScroll"/> has for what stands in it.</summary>
    internal static readonly DependencyProperty RoomProperty = DependencyProperty.RegisterAttached("Room", typeof(double), typeof(FitRows), new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

    private double _row;

    public int Head { get; init; }

    public double Least { get; init; } = 30;

    public double Most { get; init; } = 36;

    protected override Size MeasureOverride(Size available)
    {
        double head = 0, wide = 0;
        foreach (UIElement child in InternalChildren.Cast<UIElement>().Take(Head))
        {
            child.Measure(new Size(available.Width, double.PositiveInfinity));
            head += child.DesiredSize.Height;
            wide = Math.Max(wide, child.DesiredSize.Width);
        }

        int rows = Math.Max(0, InternalChildren.Count - Head);
        double room = (double)GetValue(RoomProperty);
        _row = rows == 0 || double.IsInfinity(room) ? Most : Math.Clamp(Math.Floor((room - head) / rows), Least, Most);
        foreach (UIElement child in InternalChildren.Cast<UIElement>().Skip(Head))
        {
            child.Measure(new Size(available.Width, _row));
            wide = Math.Max(wide, child.DesiredSize.Width);
        }

        return new Size(double.IsInfinity(available.Width) ? wide : available.Width, head + rows * _row);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double y = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            double height = i < Head ? InternalChildren[i].DesiredSize.Height : _row;
            InternalChildren[i].Arrange(new Rect(0, y, final.Width, height));
            y += height;
        }

        return final;
    }
}

/// <summary>Cards in columns that are at least so wide: each one goes under the shortest column, so cards of different heights leave no holes.</summary>
internal sealed class FlowColumns : Panel
{
    private readonly double _gap, _least;
    private readonly List<Rect> _places = new();

    public FlowColumns(double gap, double least, IEnumerable<UIElement> cards)
    {
        _gap = gap;
        _least = least;
        foreach (UIElement card in cards)
        {
            Children.Add(card);
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? _least : available.Width;
        int columns = Math.Max(1, (int)((width + _gap) / (_least + _gap)));
        double wide = Math.Max(0, (width - (columns - 1) * _gap) / columns);
        var down = new double[columns];
        _places.Clear();
        foreach (UIElement card in InternalChildren)
        {
            int column = Array.IndexOf(down, down.Min());
            card.Measure(new Size(wide, double.PositiveInfinity));
            _places.Add(new Rect(column * (wide + _gap), down[column], wide, card.DesiredSize.Height));
            down[column] += card.DesiredSize.Height + _gap;
        }

        return new Size(width, Math.Max(0, down.Max() - _gap));
    }

    protected override Size ArrangeOverride(Size final)
    {
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(_places[i]);
        }

        return final;
    }
}

/// <summary>Tiles of the same size side by side: as many in a row as fit with at least <see cref="MinTile"/>, evenly in rows, higher when there is room.</summary>
internal sealed class TileGrid : Panel
{
    public double MinTile { get; init; } = 150;

    public double MaxTile { get; init; } = 84;

    public double Gap { get; init; } = 12;

    private int Columns(double width)
    {
        int count = InternalChildren.Count;
        if (count == 0 || double.IsInfinity(width))
        {
            return Math.Max(1, count);
        }

        int fit = Math.Max(1, (int)((width + Gap) / (MinTile + Gap)));
        if (fit >= count)
        {
            return count;
        }

        // no row with a single tile left over: 4 stand as 2 x 2, never as 3 + 1
        while (fit > 1 && count % fit != 0)
        {
            fit--;
        }

        return fit;
    }

    protected override Size MeasureOverride(Size available)
    {
        int columns = Columns(available.Width), rows = (InternalChildren.Count + columns - 1) / columns;
        double w = double.IsInfinity(available.Width) ? double.PositiveInfinity : Math.Max(0, (available.Width - (columns - 1) * Gap) / columns);
        double high = 0, wide = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(w, double.PositiveInfinity));
            high = Math.Max(high, child.DesiredSize.Height);
            wide = Math.Max(wide, child.DesiredSize.Width);
        }

        double most = rows == 0 ? 0 : (available.Height - (rows - 1) * Gap) / rows;
        if (high > most)
        {
            // a low card: lower tiles (what stands in them gets smaller)
            high = Math.Max(20, most);
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(w, high));
            }
        }

        return new Size(double.IsInfinity(available.Width) ? columns * wide + (columns - 1) * Gap : available.Width, rows * high + Math.Max(0, rows - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (InternalChildren.Count == 0)
        {
            return final;
        }

        int columns = Columns(final.Width), rows = (InternalChildren.Count + columns - 1) / columns;
        double high = 0;
        foreach (UIElement child in InternalChildren)
        {
            high = Math.Max(high, child.DesiredSize.Height);
        }

        double w = Math.Max(0, (final.Width - (columns - 1) * Gap) / columns);
        double h = Math.Max(Math.Min(high, (final.Height - (rows - 1) * Gap) / rows), Math.Min(MaxTile, (final.Height - (rows - 1) * Gap) / rows));
        h = Math.Max(0, h);
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(new Rect(i % columns * (w + Gap), i / columns * (h + Gap), w, h));
        }

        return final;
    }
}

/// <summary>A picture over some lines. The picture keeps its height (a third of the width) as long as there is room for it, so a card that gets lower loses its empty space first; then the picture gives way, and below 48 px it goes.</summary>
internal sealed class PictureStack : Panel
{
    private const double Gap = 8;

    private double _picture;

    protected override Size MeasureOverride(Size available)
    {
        UIElement picture = InternalChildren[0], info = InternalChildren[1];
        info.Measure(new Size(available.Width, double.PositiveInfinity));
        if (info.DesiredSize.Height > available.Height)
        {
            info.Measure(available);
        }

        double width = double.IsInfinity(available.Width) ? Math.Max(240, info.DesiredSize.Width) : available.Width;
        _picture = Math.Floor(Math.Min(width * 0.34, available.Height - info.DesiredSize.Height - Gap));
        if (_picture < 48)
        {
            _picture = 0;
        }

        picture.Measure(new Size(width, _picture));
        return new Size(width, info.DesiredSize.Height + (_picture > 0 ? _picture + Gap : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        double y = _picture > 0 ? _picture + Gap : 0;
        InternalChildren[0].Arrange(new Rect(0, 0, final.Width, _picture));
        InternalChildren[1].Arrange(new Rect(0, y, final.Width, Math.Max(InternalChildren[1].DesiredSize.Height, final.Height - y)));
        return final;
    }
}

/// <summary>Shows the first of its children that fits into the height there is, the last one when none does.</summary>
internal sealed class FirstThatFits : Panel
{
    private int _shown;

    protected override Size MeasureOverride(Size available)
    {
        for (_shown = 0; _shown < InternalChildren.Count - 1; _shown++)
        {
            InternalChildren[_shown].Measure(new Size(available.Width, double.PositiveInfinity));
            if (InternalChildren[_shown].DesiredSize.Height <= available.Height)
            {
                return InternalChildren[_shown].DesiredSize;
            }
        }

        InternalChildren[_shown].Measure(new Size(available.Width, double.PositiveInfinity));
        return InternalChildren[_shown].DesiredSize;
    }

    protected override Size ArrangeOverride(Size final)
    {
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(i == _shown ? new Rect(final) : default);
        }

        return final;
    }
}

/// <summary>Chips in one row: the ones that do not fit are left out (never the chosen one) and a button for "more" stands behind them. The last two children are that button and the plus.</summary>
internal sealed class ChipRow : Panel
{
    public int Chosen { get; set; }

    public double Gap { get; init; } = 10;

    private readonly HashSet<UIElement> _shown = new();

    protected override Size MeasureOverride(Size available)
    {
        _shown.Clear();
        int count = InternalChildren.Count - 2;
        if (count < 0)
        {
            return default;
        }

        double high = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            high = Math.Max(high, child.DesiredSize.Height);
        }

        UIElement more = InternalChildren[count], plus = InternalChildren[count + 1];
        double W(UIElement e) => e.DesiredSize.Width + Gap;
        double all = 0;
        for (int i = 0; i < count; i++)
        {
            all += W(InternalChildren[i]);
        }

        double room = double.IsInfinity(available.Width) ? double.PositiveInfinity : available.Width - plus.DesiredSize.Width;
        double used = 0;
        if (all <= room)
        {
            for (int i = 0; i < count; i++)
            {
                _shown.Add(InternalChildren[i]);
            }

            used = all;
        }
        else
        {
            room -= W(more);
            _shown.Add(more);
            used = W(more);
            int chosen = Math.Clamp(Chosen, 0, count - 1);
            _shown.Add(InternalChildren[chosen]);
            room -= W(InternalChildren[chosen]);
            used += W(InternalChildren[chosen]);
            for (int i = 0; i < count; i++)
            {
                if (i == chosen)
                {
                    continue;
                }

                if (W(InternalChildren[i]) > room)
                {
                    break;
                }

                _shown.Add(InternalChildren[i]);
                room -= W(InternalChildren[i]);
                used += W(InternalChildren[i]);
            }
        }

        _shown.Add(plus);
        return new Size(used + plus.DesiredSize.Width, high);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (_shown.Contains(child))
            {
                child.Arrange(new Rect(x, (final.Height - child.DesiredSize.Height) / 2, child.DesiredSize.Width, child.DesiredSize.Height));
                x += child.DesiredSize.Width + Gap;
            }
            else
            {
                child.Arrange(new Rect(0, 0, 0, 0));
            }
        }

        return final;
    }
}
