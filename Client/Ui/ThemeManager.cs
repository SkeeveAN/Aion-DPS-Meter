using System.Windows;
using System.Windows.Media;

namespace AionDPS.Ui;

/// <summary>
/// Swaps the color theme and base font size at runtime. Every window's XAML refers to
/// {DynamicResource Brush.X}/Color.X/FontSize.Base rather than literal colors, and those keys live
/// in one merged dictionary per theme (Ui/Themes/*.xaml) - replacing that dictionary repaints
/// every open window, including the click-through overlay chips. Program.cs applies the saved
/// choice before the first window exists; AppCore re-applies it when Settings are saved.
/// MeterSettings.Theme/FontSize had a Settings dropdown for a long time without anything reading
/// them - this is what finally does.
/// </summary>
public static class ThemeManager
{
    public static readonly IReadOnlyList<string> Themes = new[] { "Dark", "Light", "Midnight", "Elyos", "Asmodian", "HighContrast", "Smaragd", "Amethyst", "Graphit", "Nordlicht", "Sandstein" };

    /// <summary>The built-in designs the Settings list offers (all of <see cref="Themes"/>), in this order.</summary>
    public static readonly IReadOnlyList<string> Offered = new[] { "Dark", "Smaragd", "Amethyst", "Graphit", "Nordlicht", "Sandstein", "Light", "Midnight", "Elyos", "Asmodian", "HighContrast" };

    public const string DefaultTheme = "Dark";

    /// <summary>Every token a theme must define - SelfCheck verifies each dictionary against this list.</summary>
    public static readonly IReadOnlyList<string> Tokens = new[]
    {
        "Window", "TitleBar", "Panel", "RowAlt", "Control", "ControlRaised", "ControlHover", "ControlHoverStrong",
        "Border", "ScrollThumb", "CheckBorder", "CheckBorderHover", "TextDisabled", "TextMuted", "TextSubtle", "Text",
        "Accent", "RowEnemy", "OverlayBg", "OverlayEnemy", "OverlayText", "Warning", "WarningSoft", "Danger", "DangerSoft",
    };

    private static ResourceDictionary? _active;
    private static string _signature = "";

    /// <summary>Counts the applied looks: a window that paints itself once from the theme (the main window of the new interface) compares it to know it must be built again.</summary>
    public static int Version { get; private set; }

    /// <summary>A copy of a colour of the active theme that cannot change any more (a painted window keeps it until it is built again).</summary>
    public static Brush Resolve(string key, Color fallback)
    {
        Color c = Application.Current?.TryFindResource(key) is SolidColorBrush b ? b.Color : fallback;
        var copy = new SolidColorBrush(c);
        copy.Freeze();
        return copy;
    }

    /// <summary>Unknown names (a settings file from a build with different themes) fall back to Dark
    /// rather than leaving every brush unresolved - an unresolved DynamicResource renders as nothing.</summary>
    public static string Normalize(string? theme) =>
        Themes.FirstOrDefault(t => string.Equals(t, theme, StringComparison.OrdinalIgnoreCase)) ?? DefaultTheme;

    public static double FontSizeFor(string? fontSize) => fontSize?.ToLowerInvariant() switch
    {
        "small" => 11.0,
        "large" => 14.0,
        _ => 12.0,
    };

    /// <summary>The chosen theme plus the user's own colours and font size from the settings.</summary>
    public static void Apply(Application app, MeterSettings settings)
    {
        ThemeFile? look = ThemeFile.Resolve(settings); // "Personal" or a saved theme file; null for a built-in theme
        Apply(app, settings.Theme, settings.FontSize, look?.ToOverrides(), look?.Bar, look?.FontSize, look?.Classes);
    }

    public static void Apply(Application app, string? theme, string? fontSize, ThemeOverrides? overrides = null, string? bar = null, double? fontPoints = null, IReadOnlyDictionary<string, string>? classColors = null)
    {
        ResourceDictionary dictionary = Build(theme, overrides);
        ClassBrushes.SetClassOverrides(classColors);
        ClassBrushes.SetBarOverride(TryParse(bar));
        if (_active is not null)
        {
            app.Resources.MergedDictionaries.Remove(_active);
        }

        app.Resources.MergedDictionaries.Add(dictionary);
        _active = dictionary;
        // only a look that really differs counts: the settings are applied over and over (every change, every save) and a new look rebuilds the shell
        string signature = string.Join(",", new[] { "Window", "TitleBar", "Panel", "Border", "Accent", "Text", "TextMuted", "TextSubtle", "Control", "ControlHoverStrong" }.Select(t => dictionary["Color." + t]));
        if (signature != _signature)
        {
            _signature = signature;
            Version++;
        }

        double size = FontPointsFor(fontSize, fontPoints);
        app.Resources["FontSize.Base"] = size;
        AddOverlayFontSizes(app.Resources, size);
    }

    public static double FontPointsFor(string? fontSize, double? fontPoints) =>
        fontPoints is double pt ? Math.Clamp(pt, MinFontPoints, MaxFontPoints) : FontSizeFor(fontSize);

    /// <summary>A theme's dictionary with the user's own colours laid over it. Not applied to
    /// anything: the theme editor's preview hangs it on its own panel, Apply on the whole application.
    /// The background colour drives the surfaces first; the single parts the user set win after it.</summary>
    public static ResourceDictionary Build(string? theme, ThemeOverrides? own)
    {
        ResourceDictionary dictionary = Load(Normalize(theme));
        // switch and PVE/PVP button are not in every theme file: they follow the accent unless set
        Set(dictionary, "Switch", (Color)dictionary["Color.Accent"]);
        Set(dictionary, "Toggle", (Color)dictionary["Color.Accent"]);
        if (own is null)
        {
            Derive(dictionary);
            return dictionary;
        }

        Color? bg = TryParse(own.Background);
        if (bg is Color b)
        {
            ApplyBackground(dictionary, b);
        }

        Color window = (Color)dictionary["Color.Window"];
        if (TryParse(own.Panel) is Color panel)
        {
            Set(dictionary, "Panel", panel);
            Set(dictionary, "RowAlt", Mix(panel, window, 0.5));
        }

        if (TryParse(own.Control) is Color control)
        {
            Color toward = IsDark(control) ? Colors.White : Colors.Black;
            Set(dictionary, "Control", control);
            Set(dictionary, "ControlRaised", Mix(control, toward, 0.05));
            Set(dictionary, "ControlHover", Mix(control, toward, 0.05));
            Set(dictionary, "ControlHoverStrong", Mix(control, toward, 0.12));
        }

        if (TryParse(own.TitleBar) is Color title)
        {
            Set(dictionary, "TitleBar", title);
        }

        if (TryParse(own.Switch) is Color sw)
        {
            Set(dictionary, "Switch", sw);
        }

        if (TryParse(own.Toggle) is Color toggle)
        {
            Set(dictionary, "Toggle", toggle);
        }

        if (TryParse(own.Text) is Color f)
        {
            ApplyText(dictionary, f, bg ?? window);
        }

        Derive(dictionary);
        return dictionary;
    }

    /// <summary>The colours of the main window that follow from a theme's own ones, so every theme and the player's own colours have them without another entry in the files:
    /// Nav (header and menu, between the window and the cards), Inset (the track of a bar, a row on a card), RowLine (the line between two rows), IconDim (the symbols of a card's head),
    /// OnAccent (the writing on a filled button), Tile (the soft gradient of a figure's tile) and CardEdge with its thickness (a hairline of light along the top of a card; a real frame where the card would not stand out:
    /// the light themes and the one with strong lines).</summary>
    private static void Derive(ResourceDictionary d)
    {
        Color window = (Color)d["Color.Window"], panel = (Color)d["Color.Panel"], control = (Color)d["Color.Control"], raised = (Color)d["Color.ControlRaised"], border = (Color)d["Color.Border"];
        bool dark = IsDark(panel);
        bool strongLines = Math.Abs(Light(border) - Light(panel)) > 120;
        Set(d, "Nav", Mix(window, panel, 0.25));
        Set(d, "Inset", dark ? Mix(window, panel, 0.15) : control);
        Set(d, "RowLine", Mix(panel, border, strongLines ? 0.35 : 0.7));
        Set(d, "IconDim", Mix((Color)d["Color.TextMuted"], panel, 0.4));
        Set(d, "OnAccent", Light((Color)d["Color.Accent"]) > 140 ? Color.FromRgb(0x1C, 0x12, 0x04) : Colors.White); // the writing on a filled accent button
        var tile = new LinearGradientBrush(Mix(panel, raised, 0.8), Mix(panel, raised, 0.2), new Point(0.3, 0), new Point(0.7, 1));
        tile.Freeze();
        d["Brush.Tile"] = tile;
        bool frame = !dark || strongLines;
        d["Brush.CardEdge"] = new SolidColorBrush(frame ? border : Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));
        d["Thickness.CardEdge"] = frame ? new Thickness(1) : new Thickness(0, 1, 0, 0);
    }

    private static double Light(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

    /// <summary>How well one colour stands out from the other (1 to 21, the measure of the web's accessibility rules: 4.5 for normal text).</summary>
    internal static double Contrast(Color a, Color b)
    {
        static double Lum(Color c)
        {
            static double Ch(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }

        double la = Lum(a), lb = Lum(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The colour as a text on a card: lighter in a dark theme, darker in a light one, until it can be read there.</summary>
    internal static Color Readable(Color c)
    {
        Color panel = ((SolidColorBrush)Resolve("Brush.Panel", Color.FromRgb(0x12, 0x21, 0x2D))).Color, towards = IsDark(panel) ? Colors.White : Colors.Black;
        for (int step = 0; step < 12 && Contrast(c, panel) < 6; step++)
        {
            c = Mix(c, towards, 0.1);
        }

        return c;
    }

    /// <summary>The overlay texts' sizes scaled by the base size (12 pt = their standard sizes).</summary>
    public static void AddOverlayFontSizes(ResourceDictionary resources, double basePoints)
    {
        foreach (double pt in OverlayPictures.TextSizes)
        {
            resources[OverlayPictures.SizeKey(pt)] = pt * basePoints / 12.0;
        }
    }

    public const double MinFontPoints = 9;
    public const double MaxFontPoints = 20;

    /// <summary>"#RRGGBB" (or "#AARRGGBB") to a colour; null for empty or invalid text.</summary>
    public static Color? TryParse(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return null;
        }

        try
        {
            return (Color)ColorConverter.ConvertFromString(hex.Trim());
        }
        catch (FormatException)
        {
            return null;
        }
    }

    internal static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

    internal static bool IsDark(Color c) => Light(c) < 140;

    private static void Set(ResourceDictionary d, string token, Color c)
    {
        d[$"Color.{token}"] = c;
        d[$"Brush.{token}"] = new SolidColorBrush(c);
    }

    /// <summary>One background colour drives the surfaces: panels, rows, controls and borders step
    /// away from it toward white on a dark background and toward black on a light one.</summary>
    private static void ApplyBackground(ResourceDictionary d, Color bg)
    {
        Color toward = IsDark(bg) ? Colors.White : Colors.Black;
        Set(d, "Window", bg);
        Set(d, "TitleBar", IsDark(bg) ? Mix(bg, Colors.Black, 0.3) : Mix(bg, Colors.Black, 0.06));
        Set(d, "Panel", Mix(bg, toward, 0.06));
        Set(d, "RowAlt", Mix(bg, toward, 0.03));
        Set(d, "Control", Mix(bg, toward, 0.09));
        Set(d, "ControlRaised", Mix(bg, toward, 0.13));
        Set(d, "ControlHover", Mix(bg, toward, 0.13));
        Set(d, "ControlHoverStrong", Mix(bg, toward, 0.2));
        Set(d, "Border", Mix(bg, toward, 0.2));
        Set(d, "ScrollThumb", Mix(bg, toward, 0.28));
        Set(d, "CheckBorder", Mix(bg, toward, 0.2));
        Set(d, "CheckBorderHover", Mix(bg, toward, 0.35));
        Color overlay = Color.FromArgb(0x99, bg.R, bg.G, bg.B);
        d["Color.OverlayBg"] = overlay;
        d["Brush.OverlayBg"] = new SolidColorBrush(overlay);
    }

    private static void ApplyText(ResourceDictionary d, Color text, Color bg)
    {
        Set(d, "Text", text);
        Set(d, "OverlayText", text);
        Set(d, "TextSubtle", Mix(text, bg, 0.25));
        Set(d, "TextMuted", Mix(text, bg, 0.45));
        Set(d, "TextDisabled", Mix(text, bg, 0.62));
    }

    /// <summary>Loads a theme's compiled dictionary. Relative component URI, not a pack URI with the
    /// assembly name: the assembly is called "Aion DPS", and a space inside a pack authority is
    /// one more thing that can go wrong for no gain.</summary>
    public static ResourceDictionary Load(string theme) =>
        (ResourceDictionary)Application.LoadComponent(new Uri($"/Ui/Themes/{Normalize(theme)}.xaml", UriKind.Relative));

    /// <summary>Tokens a theme leaves undefined - empty for a complete theme.</summary>
    public static IReadOnlyList<string> MissingTokens(string theme)
    {
        ResourceDictionary dictionary = Load(theme);
        return Tokens
            .SelectMany(t => new[] { $"Color.{t}", $"Brush.{t}" })
            .Where(key => !dictionary.Contains(key))
            .ToList();
    }
}

/// <summary>The colours the user set over a theme ("#RRGGBB" or null for the theme's own).</summary>
public sealed record ThemeOverrides(string? Background, string? TitleBar, string? Panel, string? Control, string? Switch, string? Toggle, string? Text);
