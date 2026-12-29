using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Data;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// Who a page is about: portrait, name, class and level, server and legion; on the right what the page adds. The portraits are the ones of the website (<see cref="Upload.PortraitClient"/>), fetched once
/// per character and session for all pages together.
/// </summary>
internal static class WhoCard
{
    internal const double Height = 110;

    private static readonly Dictionary<string, BitmapImage> Portraits = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Asked = new(StringComparer.Ordinal);

    /// <summary>A portrait came: the page draws its card again.</summary>
    internal static event Action? PortraitCame;

    /// <summary>Class, level, faction, server and legion of an own character as the character list of the login has them, else its file on this computer.</summary>
    private static (string Class, int Level, string? Faction, int Server, string? Legion) Identity(string name)
    {
        TicketCharacter? listed = Aion2Tickets.Snapshot().FirstOrDefault(c => c.Name == name && c.ClassCode > 0);
        Aion2SavedCharacter? saved = listed is null ? Aion2CharacterStore.Saved().FirstOrDefault(c => c.Name == name) : null;
        int code = listed?.ClassCode ?? saved?.ClassCode ?? 0;
        return (Aion2SkillNames.ClassFromCode(code) ?? "?", listed?.Level ?? saved?.Level ?? 0, Aion2SkillNames.FactionOfCode(code), listed?.ServerId ?? saved?.ServerId ?? 0, listed?.Legion);
    }

    /// <summary>The card of an own character.</summary>
    internal static RoundedBox Build(string name, UIElement right)
    {
        (string cls, int level, string? faction, int server, string? legion) = Identity(name);
        return Build(name, cls, level, faction, server, legion, right);
    }

    internal static RoundedBox Build(string name, string className, int level, string? faction, int serverId, string? legion, UIElement right)
    {
        Grid row = Columns(0, -1, 0);
        StartPortraitLoad(name, serverId);
        BitmapImage? portrait = Portraits.GetValueOrDefault(serverId + "/" + name);
        if (portrait is not null)
        {
            var picture = new Image { Source = portrait, Width = 154, Stretch = Stretch.Uniform, Margin = new Thickness(-35, -2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            // a canvas does not cut the picture to its own size while measuring it, only when it is drawn
            var frame = new Canvas { Width = 86, ClipToBounds = true, OpacityMask = Fixed(new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), GradientStops = { new GradientStop(Colors.Black, 0.78), new GradientStop(Colors.Transparent, 1) } }) };
            frame.Children.Add(picture);
            Put(row, frame, 0);
        }
        else if (OverlayPictures.Load(Aion2Artwork.ClassEmblemPath(className)) is { } emblem)
        {
            Put(row, new Image { Source = emblem, Width = 58, Height = 58, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }, 0);
        }

        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(portrait is null ? 16 : 10, 0, 12, 2) };
        TextBlock title = Text(name, "Brush.Text", 27);
        title.FontWeight = FontWeights.Bold;
        title.LineHeight = 31;
        title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        who.Children.Add(title);
        LocalizationManager loc = LocalizationManager.Instance;
        AddLine(who, Aion2Artwork.ClassEmblemPath(className), className == "?" ? "" : ClassCatalog.DisplayName(className, loc.Language), level > 0 ? string.Format(loc["PetFarm.Level"], level) : "");
        AddLine(who, faction is null ? null : Path.Combine(AppContext.BaseDirectory, "assets", "races", "icons", faction + ".png"),
            serverId > 0 ? Aion2Servers.ShortNameOf(serverId, loc.Language) : "", legion is { Length: > 0 } ? $"{loc["Main.FilterLegion"]} {legion}" : "");
        Put(row, who, 1);
        Put(row, right, 2);
        var card = new RoundedBox { Height = Height, CornerRadius = new CornerRadius(CardRadius), Background = Ground(), Child = row };
        card.SetResourceReference(Border.BorderBrushProperty, "Brush.CardEdge");
        card.SetResourceReference(Border.BorderThicknessProperty, "Thickness.CardEdge");
        return card;
    }

    /// <summary>The ground of a card on top of a page: the panel colour with a blue that fades to the right.</summary>
    internal static Brush Ground()
    {
        Color panel = Tone("Brush.Panel"), blue = Color.FromRgb(0x2A, 0x62, 0x93);
        double strength = ThemeManager.IsDark(panel) ? 0.385 : 0.2;
        var ground = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.3) };
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(panel, blue, strength), 0));
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(panel, blue, strength * 0.3), 0.55));
        ground.GradientStops.Add(new GradientStop(panel, 1));
        return Fixed(ground);
    }

    /// <summary>A small picture and what is known of the words behind it.</summary>
    private static void AddLine(StackPanel who, string? picture, params string[] words)
    {
        string text = string.Join(" · ", words.Where(x => x.Length > 0));
        if (text.Length == 0)
        {
            return;
        }

        Grid line = Columns(0, -1);
        line.Margin = new Thickness(0, 3, 0, 0);
        if (OverlayPictures.Load(picture) is { } image)
        {
            Put(line, new Image { Source = image, Width = 16, Height = 16, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center }, 0);
        }

        Put(line, new Fitted(Text(text, "Brush.TextSubtle", 13)) { ToolTip = text }, 1);
        who.Children.Add(line);
    }

    internal static string FingerprintOf(int serverId) =>
        "aion2:" + System.Text.RegularExpressions.Regex.Replace(Aion2Servers.NameOf(serverId).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    /// <summary>The portrait of a character, null while it is on its way (then <see cref="PortraitCame"/> tells) or when there is none.</summary>
    internal static BitmapImage? PortraitOf(string name, int serverId)
    {
        StartPortraitLoad(name, serverId);
        return Portraits.GetValueOrDefault(serverId + "/" + name);
    }

    /// <summary>For the pictures: the portrait of a character from a file.</summary>
    internal static void SetPortrait(string name, int serverId, string file) => Portraits[serverId + "/" + name] = Picture(file);

    internal static void SetPortrait(string name, string file) => SetPortrait(name, Identity(name).Server, file);

    /// <summary>Fetches the portrait once per character and session (what the website holds for the character can always be read; the restricted mode excepted), never in the headless picture modes. Errors leave the page without it.</summary>
    private static void StartPortraitLoad(string name, int serverId)
    {
        string key = serverId + "/" + name;
        if (AppCore.Headless || PrivacyConsent.Restricted || serverId <= 0 || string.IsNullOrEmpty(name) || Portraits.ContainsKey(key) || Asked.Contains(key) || !MeterSettings.Load().AutoUploadProfile)
        {
            return;
        }

        Asked.Add(key);
        string fingerprint = FingerprintOf(serverId);
        Dispatcher window = Dispatcher.CurrentDispatcher;
        _ = Task.Run(async () =>
        {
            if (await Upload.PortraitClient.GetAsync(name, fingerprint) is not { } file)
            {
                return;
            }

            try
            {
                BitmapImage image = Picture(file);
                await window.BeginInvoke(() =>
                {
                    Portraits[key] = image;
                    PortraitCame?.Invoke();
                });
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or TaskCanceledException)
            {
                // no portrait
            }
        });
    }

    private static BitmapImage Picture(string file)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(file, UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
