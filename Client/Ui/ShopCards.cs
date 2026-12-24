using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>
/// Where the Black Cloud shop draws its ten cards, its tabs and its closing cross. Measured on two pictures of the shop (3440 x 1440, 11 October 2026: the special
/// and the skin tab, the same ten places on both). Units: pixels of a game window 1440 high, across from the middle of the window (the shop is centred); other sizes are scaled.
/// </summary>
public static class ShopLayout
{
    public const int Slots = 10;
    public const double CardWidth = 225;

    /// <summary>The upper left corner of every card: six in the upper row, four in the lower one.</summary>
    private static readonly (double X, double Y)[] Cards =
    {
        (-927, 332), (-601, 406), (-275, 431), (51, 431), (378, 406), (704, 332),
        (-864, 740), (-538, 798), (314, 798), (641, 740),
    };

    /// <summary>The part of the window the cards take (the overlay covers no more than that).</summary>
    public static readonly Rect Area = new(-940, 320, 1880, 840);

    public static Point CardAt(int slot) => new(Cards[slot].X, Cards[slot].Y);

    /// <summary>Pixels of the game window per unit: by its height; a window narrower than 16:9 by its width.</summary>
    public static double Scale(double width, double height) => Math.Min(height / 1440.0, width / 2560.0);

    /// <summary>The tab (0 special, 1 pets, 2 skins) under a point of the game window, null: none.</summary>
    public static int? TabAt(double x, double y, double width, double height)
    {
        double scale = Scale(width, height);
        double ux = (x - width / 2) / scale, uy = y / scale;
        if (uy is < 70 or > 140)
        {
            return null;
        }

        int tab = (int)Math.Round(ux / 255) + 1; // the tabs stand 255 apart, the pets in the middle
        return tab is >= 0 and <= 2 && Math.Abs(ux - (tab - 1) * 255) <= 100 ? tab : null;
    }

    /// <summary>Whether a point of the game window is on the cross that closes the shop (upper right corner).</summary>
    public static bool OnClose(double x, double y, double width, double height)
    {
        double scale = Scale(width, height);
        return Math.Abs((width - x) / scale - 52) <= 32 && Math.Abs(y / scale - 55) <= 32;
    }
}

/// <summary>Says on the pet cards of the Black Cloud shop itself what the player has of each pet: level, species and progress (level 0 with the souls so far for a pet not owned yet), the top level in green.</summary>
public sealed class ShopCardsWindow : Window
{
    private static readonly Color Gold = Color.FromRgb(0xFF, 0xBA, 0x42), Green = Color.FromRgb(0x5F, 0xD3, 0x7A);
    private const int BarParts = 15;

    private readonly Viewbox _view = new() { Stretch = Stretch.Uniform };
    private string _shown = "";
    private System.Drawing.Rectangle _place;

    public ShopCardsWindow()
    {
        Title = "Aion DPS Shop Cards";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false; // the game keeps the keyboard
        Topmost = true;
        IsHitTestVisible = false;
        AltTabHidden.Apply(this);
        Content = _view;
    }

    /// <summary>Draws the cards of a tab over the game window (its client area in screen pixels).</summary>
    public void ShowOver(System.Drawing.Rectangle game, IReadOnlyList<Aion2ShopPet> pets, IReadOnlyDictionary<int, Aion2PetState> owned)
    {
        string key = LocalizationManager.Instance.Language + string.Concat(pets.Select(p => $"|{p.Slot}:{p.PetId}:{owned.GetValueOrDefault(p.PetId)}"));
        if (key != _shown)
        {
            _shown = key;
            _view.Child = Build(pets, owned);
        }

        double scale = ShopLayout.Scale(game.Width, game.Height);
        Rect area = ShopLayout.Area;
        var place = new System.Drawing.Rectangle((int)Math.Round(game.X + game.Width / 2.0 + area.X * scale), (int)Math.Round(game.Y + area.Y * scale),
            (int)Math.Round(area.Width * scale), (int)Math.Round(area.Height * scale));
        bool appeared = !IsVisible;
        if (appeared)
        {
            Show();
            using var native = new NativeOverlay(this);
            native.SetClickThrough(true);
        }

        if (appeared || place != _place)
        {
            _place = place;
            NativeOverlay.Place(new WindowInteropHelper(this).Handle, place); // screen pixels: right on every monitor scaling
        }
    }

    public void RaiseToFront()
    {
        if (IsVisible)
        {
            NativeOverlay.KeepOnTop(new WindowInteropHelper(this).Handle);
        }
    }

    /// <summary>The labels of one tab on a canvas of <see cref="ShopLayout.Area"/>.</summary>
    public static Canvas Build(IReadOnlyList<Aion2ShopPet> pets, IReadOnlyDictionary<int, Aion2PetState> owned)
    {
        var canvas = new Canvas { Width = ShopLayout.Area.Width, Height = ShopLayout.Area.Height };
        foreach (Aion2ShopPet pet in pets.Where(p => p.Slot is >= 0 and < ShopLayout.Slots))
        {
            FrameworkElement label = Label(owned.GetValueOrDefault(pet.PetId) ?? new Aion2PetState(pet.PetId, 0, 0));
            Point card = ShopLayout.CardAt(pet.Slot);
            Canvas.SetLeft(label, card.X - ShopLayout.Area.X + (ShopLayout.CardWidth - label.Width) / 2);
            Canvas.SetTop(label, card.Y - ShopLayout.Area.Y + 176); // over the lower part of the picture: name, "owned" and price stay free
            canvas.Children.Add(label);
        }

        return canvas;
    }

    private static FrameworkElement Label(Aion2PetState state)
    {
        var loc = LocalizationManager.Instance;
        bool top = state.Level >= Aion2Pets.TopLevel;
        Color accent = top ? Green : Gold;
        UIElement content;
        if (top)
        {
            content = Fit(Text(string.Format(loc["PetFarm.Max"], state.Level), 18, accent));
        }
        else
        {
            int needed = Aion2Pets.ProgressNeeded(state.Level);
            var head = new DockPanel { LastChildFill = true };
            var level = new Border
            {
                Background = new SolidColorBrush(Gold), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), VerticalAlignment = VerticalAlignment.Center,
                Child = Text(string.Format(loc["PetFarm.Level"], state.Level), 14, Color.FromRgb(0x1A, 0x12, 0x05)),
            };
            var count = Text($"{state.Progress}/{needed}", 17, Colors.White);
            DockPanel.SetDock(level, Dock.Left);
            DockPanel.SetDock(count, Dock.Right);
            head.Children.Add(level);
            head.Children.Add(count);
            (string species, Color tint) = SpeciesOf(state.PetId, loc.Language);
            var name = Fit(Text(species, 15, tint));
            name.Margin = new Thickness(6, 0, 6, 0);
            head.Children.Add(name);

            var bar = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Height = 5, Margin = new Thickness(0, 5, 0, 0) };
            int parts = Math.Min(BarParts, needed); // the 5 souls of a new pet are one part each
            int filled = Math.Min(parts, state.Progress * parts / needed);
            for (int i = 0; i < parts; i++)
            {
                bar.Children.Add(new Border { Margin = new Thickness(1, 0, 1, 0), Background = new SolidColorBrush(i < filled ? Gold : Color.FromRgb(0x4A, 0x55, 0x60)) });
            }

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(head);
            stack.Children.Add(bar);
            content = stack;
        }

        return new Border
        {
            Width = 209, Height = 54, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 3, 8, 3), BorderThickness = new Thickness(1.5),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x0E, 0x18, 0x20)), BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, accent.R, accent.G, accent.B)), Child = content,
        };
    }

    private static TextBlock Text(string text, double size, Color color) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A text that gets smaller instead of being cut off where a language needs more room.</summary>
    private static Viewbox Fit(TextBlock text) => new() { Child = text, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Center };

    private static (string Name, Color Tint) SpeciesOf(int petId, string language)
    {
        int index = Array.IndexOf(Aion2Pets.Species, Aion2Pets.SpeciesOf(petId));
        Color[] tints = { Color.FromRgb(0x4F, 0xB6, 0xF2), Color.FromRgb(0xF2, 0x8B, 0x5A), Color.FromRgb(0x5F, 0xD3, 0x9A), Color.FromRgb(0xC0, 0x8C, 0xF2), Color.FromRgb(0xF2, 0xD0, 0x6B) };
        return index < 0 ? ("", Colors.White) : (Aion2Artwork.SpeciesName(index + 2, language), tints[index]); // the game counts the species from 2 (Cognia)
    }
}
