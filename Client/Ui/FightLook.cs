using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.History;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>What the parts of the page "fights" have in common: colours that follow from the theme, cut-outs of the boss cards, round class emblems, buttons, the small menu and the words for times and numbers.</summary>
internal static class FightLook
{
    // ───────────────────────────── colours ─────────────────────────────

    internal static Color Good => Tone("Brush.Heal");

    internal static Color Bad => ThemeManager.Mix(Tone("Brush.Danger"), Tone("Brush.DangerSoft"), 0.5);

    internal static Color Gold => Tone("Brush.Accent");

    /// <summary>The ground of what is chosen or under the mouse: a breath of the accent colour.</summary>
    internal static Color Chosen => ThemeManager.Mix(Tone("Brush.Window"), Gold, 0.17);

    /// <summary>The ground of a lost fight.</summary>
    internal static Color Lost => ThemeManager.Mix(Tone("Brush.Window"), Bad, 0.14);

    /// <summary>The blue of the bars that belong to no player, and of the blocks of the time strip.</summary>
    internal static readonly Color Steel = Color.FromRgb(0x3D, 0x64, 0x80), Teal = Color.FromRgb(0x2D, 0x8A, 0x78);

    internal static Color Clear(Color c, double share) => Color.FromArgb((byte)Math.Round(255 * share), c.R, c.G, c.B);

    /// <summary>The colour of a class on this theme.</summary>
    internal static Color OfClass(string className) => ClassBrushes.ClassColor(className);

    // ───────────────────────────── pictures ─────────────────────────────

    private static readonly Dictionary<string, BitmapSource> GreyOnes = new();

    private static BitmapSource Grey(string path, BitmapSource picture)
    {
        if (!GreyOnes.TryGetValue(path, out BitmapSource? grey))
        {
            grey = new FormatConvertedBitmap(picture, PixelFormats.Gray8, null, 0);
            grey.Freeze();
            GreyOnes[path] = grey;
        }

        return grey;
    }

    /// <summary>A cut-out of a boss's card around his face, <paramref name="share"/> of the card wide; null for a boss without a card.</summary>
    internal static Brush? BossCut(string boss, double width, double height, double share, bool grey = false)
    {
        string? path = Aion2Artwork.BossCardPath(boss);
        if (path is null || OverlayPictures.Load(path) is not BitmapSource picture)
        {
            return null;
        }

        (double x, double y) = Aion2Artwork.BossCardFocus(boss);
        double w = share, h = share * picture.PixelWidth / picture.PixelHeight * height / width;
        if (h > 1)
        {
            (w, h) = (w / h, 1);
        }

        return Fixed(new ImageBrush(grey ? Grey(path, picture) : picture)
        {
            Viewbox = new Rect(Math.Clamp(x - w / 2, 0, 1 - w), Math.Clamp(y - h / 2, 0, 1 - h), w, h),
            Stretch = Stretch.Fill,
            Opacity = grey ? 0.62 : 1,
        });
    }

    /// <summary>The picture of a boss at the left of a tile, running out into the tile's ground; a boss without a picture gets a sign.</summary>
    internal static Grid BossStrip(string boss, double width, double height, double share, Color ground, bool lost, double from = 0.45)
    {
        var strip = new Grid { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true };
        if (BossCut(boss, width, height, share, lost) is { } picture)
        {
            var ground1 = new Border { Background = picture };
            RenderOptions.SetBitmapScalingMode(ground1, BitmapScalingMode.HighQuality);
            strip.Children.Add(ground1);
            strip.Children.Add(new Border { Background = Run(ground, from), Margin = new Thickness(0, 0, -1, 0) });
        }
        else
        {
            strip.Children.Add(Icon("skull", Math.Min(22, height * 0.5), "Brush.IconDim"));
        }

        return strip;
    }

    /// <summary>From nothing (at a share of the width) to a colour at the right edge.</summary>
    internal static Brush Run(Color to, double from) => Fixed(new LinearGradientBrush(
        new GradientStopCollection { new GradientStop(Clear(to, 0), from), new GradientStop(Clear(to, 0.55), from + (1 - from) * 0.5), new GradientStop(to, 1) }, new Point(0, 0), new Point(1, 0)));

    /// <summary>A round picture of a boss with a ring: green when he was beaten, red when not.</summary>
    internal static Grid Medal(string boss, double size, bool beaten, bool lostOnce, Color ground)
    {
        var medal = new Grid { Width = size + 7, Height = size + 7 };
        medal.Children.Add(new Border { CornerRadius = new CornerRadius(size), BorderThickness = new Thickness(1.6), BorderBrush = Solid(beaten ? ThemeManager.Mix(Good, ground, 0.25) : Bad) });
        var round = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = BossCut(boss, size, size, 0.27, !beaten) ?? Solid(Tone("Brush.Inset")), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (Aion2Artwork.BossCardPath(boss) is null)
        {
            round.Child = Icon("skull", size * 0.55, "Brush.IconDim");
        }

        RenderOptions.SetBitmapScalingMode(round, BitmapScalingMode.HighQuality);
        medal.Children.Add(round);
        if (lostOnce)
        {
            medal.Children.Add(new Border
            {
                Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), Background = Solid(Bad), BorderBrush = Solid(ground), BorderThickness = new Thickness(1.6), Margin = new Thickness(0, -3, -3, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = InkIcon("close", 9, Color.FromRgb(0x2B, 0x0B, 0x07), 3.4),
            });
        }

        return medal;
    }

    internal static System.Windows.Shapes.Path InkIcon(string name, double size, Color ink, double stroke = 1.7)
    {
        System.Windows.Shapes.Path icon = Icon(name, size, null, stroke);
        icon.Stroke = Solid(ink);
        return icon;
    }

    /// <summary>The round emblem of a class; <paramref name="ring"/> marks the own character.</summary>
    internal static FrameworkElement Emblem(string className, double size, bool ring = false)
    {
        var emblem = new Grid { Width = size, Height = size };
        if (OverlayPictures.Load(Aion2Artwork.ClassEmblemPath(className)) is { } picture)
        {
            var image = new Image { Source = picture, Width = size, Height = size };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            emblem.Children.Add(image);
        }
        else
        {
            emblem.Children.Add(new Border { CornerRadius = new CornerRadius(size / 2), Background = Solid(Tone("Brush.Inset")), Child = Icon("face", size * 0.7, "Brush.IconDim") });
        }

        if (ring)
        {
            emblem.Children.Add(new Border { CornerRadius = new CornerRadius(size), BorderThickness = new Thickness(2), BorderBrush = Solid(Gold), Margin = new Thickness(-2) });
        }

        return emblem;
    }

    // ───────────────────────────── buttons and the small menu ─────────────────────────────

    /// <summary>A button of the page: a symbol, words or both on the ground of a control, brighter under the mouse.</summary>
    internal static PlainButton Button(string? icon, string? words, string name, Action click, double height = 34, double size = 13, double iconSize = 16, Color? ground = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (icon is not null)
        {
            row.Children.Add(Icon(icon, iconSize, "Brush.Text", icon == "dots" ? 3 : 1.8));
        }

        if (words is not null)
        {
            TextBlock text = Text(words, "Brush.Text", size, true);
            text.Margin = new Thickness(icon is null ? 0 : 7, 0, 0, 1);
            row.Children.Add(text);
        }

        var frame = new Border { Height = height, MinWidth = height, CornerRadius = new CornerRadius(9), Padding = words is null ? new Thickness(0) : new Thickness(icon is null ? 13 : 10, 0, 13, 0), Child = row };
        void Rest()
        {
            if (ground is { } own)
            {
                frame.Background = Solid(own);
            }
            else
            {
                frame.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
            }
        }

        Rest();
        var button = new PlainButton(frame, name, click) { VerticalAlignment = VerticalAlignment.Center };
        button.MouseEnter += (_, _) => frame.SetResourceReference(Border.BackgroundProperty, "Brush.ControlHoverStrong");
        button.MouseLeave += (_, _) => Rest();
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : 0.4;
        return button;
    }

    /// <summary>A symbol to click without a ground of its own.</summary>
    internal static PlainButton Sign(string icon, double size, string tip, Action click, string brush = "Brush.IconDim", double stroke = 1.7, double pad = 5)
    {
        System.Windows.Shapes.Path path = Icon(icon, size, brush, stroke);
        var place = new Border { Background = Brushes.Transparent, Padding = new Thickness(pad), Child = path };
        var button = new PlainButton(place, tip, click) { ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
        button.MouseEnter += (_, _) => path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brush == "Brush.Accent" ? brush : "Brush.Text");
        button.MouseLeave += (_, _) => path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brush);
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : 0.3;
        return button;
    }

    /// <summary>Choices side by side on a dark ground, the chosen one lifted.</summary>
    internal static Border Choice(IEnumerable<(string? Icon, string Words, bool On, Action Click)> choices, double height = 29, double size = 13, bool fill = false, double pad = 13)
    {
        List<(string? Icon, string Words, bool On, Action Click)> all = choices.ToList();
        Grid row = Columns(all.Select(_ => fill ? -1.0 : 0).ToArray());
        for (int i = 0; i < all.Count; i++)
        {
            (string? icon, string words, bool on, Action click) = all[i];
            string ink = on ? "Brush.Text" : "Brush.TextSubtle";
            var part = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (icon is not null)
            {
                System.Windows.Shapes.Path sign = Icon(icon, size + 1.5, on ? "Brush.Accent" : ink, 1.8);
                sign.Margin = new Thickness(0, 0, words.Length > 0 ? 6 : 0, 0);
                part.Children.Add(sign);
            }

            TextBlock text = Text(words, ink, size, true);
            text.Margin = new Thickness(0, 0, 0, 1);
            part.Children.Add(text);
            var pill = new Border { Height = height, CornerRadius = new CornerRadius(7), Padding = new Thickness(pad, 0, pad, 0), Background = Brushes.Transparent, Child = fill ? new Fitted2(part) : part };
            if (on)
            {
                pill.SetResourceReference(Border.BackgroundProperty, "Brush.ControlHoverStrong");
            }

            var button = new PlainButton(pill, words, click);
            if (!on)
            {
                button.MouseEnter += (_, _) => pill.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
                button.MouseLeave += (_, _) => pill.Background = Brushes.Transparent;
            }

            Put(row, button, i);
        }

        var ground = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = fill ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, Child = row };
        ground.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        return ground;
    }

    /// <summary>A switch that is on or off, with its name beside it.</summary>
    internal static PlainButton OnOff(string name, bool on, Action<bool> changed, string? tip = null)
    {
        var knob = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Margin = new Thickness(2) };
        var track = new Border { Width = 36, Height = 20, CornerRadius = new CornerRadius(10), Child = knob };
        void Show()
        {
            knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            knob.SetResourceReference(Border.BackgroundProperty, on ? "Brush.OnAccent" : "Brush.TextMuted");
            track.SetResourceReference(Border.BackgroundProperty, on ? "Brush.Accent" : "Brush.Control");
        }

        Show();
        TextBlock words = Text(name, "Brush.TextSubtle", 13, true);
        words.Margin = new Thickness(9, 0, 0, 1);
        return new PlainButton(new Border { Background = Brushes.Transparent, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { track, words } } }, name, () =>
        {
            on = !on;
            Show();
            changed(on);
        }) { ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>A small menu under a button: a symbol and words per line; a line without words is a gap, one without a click cannot be chosen now.</summary>
    internal static void Menu(FrameworkElement under, IEnumerable<(string? Icon, string Words, bool On, Action? Click)> lines, PlacementMode place = PlacementMode.Bottom)
    {
        var popup = new Popup { PlacementTarget = under, Placement = place, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4, PopupAnimation = PopupAnimation.Fade };
        popup.Child = MenuSheet(lines, () => popup.IsOpen = false);
        popup.IsOpen = true;
    }

    /// <summary>The sheet of a <see cref="Menu"/> (its own method for the pictures: a popup is a window of its own there).</summary>
    internal static Border MenuSheet(IEnumerable<(string? Icon, string Words, bool On, Action? Click)> lines, Action close)
    {
        var stack = new StackPanel { MinWidth = 190 };
        foreach ((string? icon, string line1, bool on, Action? click) in lines)
        {
            string[] said = line1.Split('\t'); // after a tab: what the mouse says about the line
            string words = said[0];
            if (words.Length == 0)
            {
                Border gap = RowLine();
                gap.Margin = new Thickness(8, 5, 8, 5);
                stack.Children.Add(gap);
                continue;
            }

            Grid line = Columns(24, 0);
            if (icon is not null)
            {
                System.Windows.Shapes.Path sign = Icon(icon, 16, on ? "Brush.Accent" : "Brush.TextSubtle", icon == "dots" ? 3 : 1.8);
                sign.HorizontalAlignment = HorizontalAlignment.Left;
                Put(line, sign, 0);
            }

            Put(line, Text(words, on ? "Brush.Accent" : "Brush.Text", 13.5, on), 1);
            var row = new Border { Child = line, Padding = new Thickness(10, 7, 14, 8), CornerRadius = new CornerRadius(7), Background = Brushes.Transparent };
            var button = new PlainButton(row, words, () =>
            {
                close();
                click?.Invoke();
            }) { IsEnabled = click is not null, Opacity = click is null ? 0.4 : 1, ToolTip = said.Length > 1 ? said[1] : null };
            button.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
            button.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            stack.Children.Add(button);
        }

        var frame = new Border { Padding = new Thickness(6), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = stack, Margin = new Thickness(0, 0, 12, 12), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.5 } };
        frame.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        frame.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        System.Windows.Documents.TextElement.SetFontFamily(frame, new FontFamily("Segoe UI"));
        return frame;
    }

    // ───────────────────────────── words ─────────────────────────────

    internal static string Loc(string key) => LocalizationManager.Instance[key];

    internal static string Say(string key, params object[] parts) => string.Format(CultureInfo.CurrentCulture, Loc(key), parts);

    internal static string Num(double n) => Math.Round(n).ToString("N0", CultureInfo.CurrentCulture);

    internal static string Part(double n, int digits = 0) => n.ToString("N" + digits, CultureInfo.CurrentCulture);

    /// <summary>"64 %" as the language writes it.</summary>
    internal static string Percent(double n, int digits = 0) => LocalizationManager.Instance.Language is "en" or "zh" or "zh-TW" or "ja" or "ko" or "pt" ? Part(n, digits) + "%" : Part(n, digits) + " %";

    /// <summary>A length of a fight: "2:36", from an hour on "1:02:36".</summary>
    internal static string Clock(double seconds)
    {
        int s = (int)Math.Floor(Math.Max(0, seconds) + 0.5);
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }

    internal static string Time(DateTime at) => at.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>A large amount in few signs: "15,7 Mio", "343 Tsd", "1.520".</summary>
    internal static string Short(double n, int digits = 1) => n >= 1_000_000 ? $"{Part(n / 1e6, digits)} {Loc("Best.Million")}" : n >= 10_000 ? $"{Num(n / 1000)} {Loc("Fights.Thousand")}" : Num(n);

    /// <summary>"Today, December 29", "Sunday, December 27"; in Chinese, Japanese and Korean the weekday stands behind the day.</summary>
    internal static string DayWords(DateTime day)
    {
        CultureInfo words = TimeText.Words;
        string date = day.ToString("M", words);
        string name = (DateTime.Today - day.Date).Days switch { 0 => Loc("Sessions.Today"), 1 => Loc("Sessions.Yesterday"), _ => day.ToString("dddd", words) };
        if (LocalizationManager.Instance.Language is "zh" or "zh-TW" or "ja" or "ko")
        {
            return $"{date} ({name})";
        }

        return $"{(name.Length > 0 ? char.ToUpper(name[0], words) + name[1..] : name)}, {date}";
    }

    /// <summary>"Sunday, 27.12.": the weekday and the day in figures.</summary>
    internal static string DayShort(DateTime day)
    {
        CultureInfo words = TimeText.Words;
        string name = day.ToString("dddd", words), date = BestModel.ShortDay(day, CultureInfo.CurrentCulture);
        return LocalizationManager.Instance.Language is "zh" or "zh-TW" or "ja" or "ko" ? $"{date} ({name})" : $"{(name.Length > 0 ? char.ToUpper(name[0], words) + name[1..] : name)}, {date}";
    }

    /// <summary>"So. 27.12.": the day where there is little room.</summary>
    internal static string DayBrief(DateTime day) => LocalizationManager.Instance.Language is "zh" or "zh-TW" or "ja" or "ko"
        ? $"{BestModel.ShortDay(day, CultureInfo.CurrentCulture)} ({day.ToString("ddd", TimeText.Words)})" : $"{day.ToString("ddd", TimeText.Words)} {BestModel.ShortDay(day, CultureInfo.CurrentCulture)}";

    /// <summary>What the game calls a class in the program's language.</summary>
    internal static string ClassWord(string className) => Data.ClassCatalog.DisplayName(className, LocalizationManager.Instance.Language);
}

/// <summary>Whatever stands in it gets a little smaller where its place is too narrow (the words of a narrow choice).</summary>
internal sealed class Fitted2 : Viewbox
{
    public Fitted2(UIElement child)
    {
        StretchDirection = StretchDirection.DownOnly;
        Child = child;
    }
}

/// <summary>Shows its child only when the whole of it fits into the width there is.</summary>
internal sealed class WholeOrNot : Decorator
{
    private bool _fits;

    protected override Size MeasureOverride(Size room)
    {
        if (Child is null)
        {
            return default;
        }

        Child.Measure(new Size(double.PositiveInfinity, room.Height));
        _fits = Child.DesiredSize.Width <= room.Width;
        return _fits ? Child.DesiredSize : new Size(0, Child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size room)
    {
        Child?.Arrange(_fits ? new Rect(new Point(0, (room.Height - Child.DesiredSize.Height) / 2), Child.DesiredSize) : new Rect(0, 0, 0, 0));
        return room;
    }
}

/// <summary>A long list whose lines are drawn when they come near the part that is seen; until then an empty place of their height stands for them. Drawn again, the list stays where it was.</summary>
internal sealed class LazyRows
{
    /// <param name="Key">What the line shows, to draw it alone again.</param>
    internal sealed record Line(double Height, object? Key, Func<UIElement> Draw);

    private const double Ahead = 400;

    private readonly ScrollViewer _scroll;
    private readonly StackPanel _stack = new();
    private readonly List<(Border Place, double Top, Line Line)> _lines = new();

    public LazyRows(ScrollViewer scroll)
    {
        _scroll = scroll;
        scroll.Content = _stack;
        scroll.ScrollChanged += (_, _) => Draw();
        scroll.SizeChanged += (_, _) => Draw();
    }

    public void Set(IEnumerable<Line> lines)
    {
        _stack.Children.Clear();
        _lines.Clear();
        double top = 0;
        foreach (Line line in lines)
        {
            var place = new Border { Height = line.Height };
            _stack.Children.Add(place);
            _lines.Add((place, top, line));
            top += line.Height;
        }

        Draw();
    }

    /// <summary>Draws one line again; false when it is not in the list.</summary>
    public bool Redraw(object key)
    {
        int at = _lines.FindIndex(l => key.Equals(l.Line.Key));
        if (at < 0)
        {
            return false;
        }

        if (_lines[at].Place.Child is not null)
        {
            _lines[at].Place.Child = _lines[at].Line.Draw();
        }

        return true;
    }

    /// <summary>Scrolls so far that the whole of a line is seen.</summary>
    public void Reveal(object key)
    {
        int at = _lines.FindIndex(l => key.Equals(l.Line.Key));
        if (at < 0)
        {
            return;
        }

        double top = _lines[at].Top, bottom = top + _lines[at].Line.Height, seen = _scroll.ViewportHeight > 0 ? _scroll.ViewportHeight : _scroll.ActualHeight;
        if (top < _scroll.VerticalOffset || bottom > _scroll.VerticalOffset + seen)
        {
            _scroll.ScrollToVerticalOffset(Math.Max(0, Math.Min(top - 60, bottom - Math.Min(seen, _lines[at].Line.Height + 60))));
        }
    }

    private void Draw()
    {
        double seen = _scroll.ViewportHeight > 0 ? _scroll.ViewportHeight : 1200, from = _scroll.VerticalOffset - Ahead, to = _scroll.VerticalOffset + seen + Ahead;
        foreach ((Border place, double top, Line line) in _lines)
        {
            if (place.Child is null && top + line.Height >= from && top <= to)
            {
                place.Child = line.Draw();
            }
        }
    }
}
