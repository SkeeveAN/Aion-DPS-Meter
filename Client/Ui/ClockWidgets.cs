using System.Windows;
using System.Windows.Controls;
using AionDPS.Aion2;

namespace AionDPS.Ui;

/// <summary>
/// The clock widgets: the player's local time and the server's time, each one a widget of its own (dashboard, overlay over the game or small window).
/// The server's time is the PC clock corrected by the server clock's offset (<see cref="ServerClock"/>), shown on the server's wall clock
/// (Central European time: the tooltip of the game's mini map shows the same).
/// </summary>
public static class ClockView
{
    public const string LocalId = "clocklocal";
    public const string ServerId = "clockserver";

    public static bool IsClock(string id) => id is LocalId or ServerId;

    private static readonly TimeZoneInfo ServerZone = FindServerZone();

    private static TimeZoneInfo FindServerZone()
    {
        foreach (string id in new[] { "Europe/Berlin", "W. Europe Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // the other name of the same zone (Windows / IANA)
            }
        }

        return TimeZoneInfo.Utc;
    }

    /// <summary>The time the widget shows for a moment.</summary>
    public static DateTime TimeOf(string id, DateTime nowLocal) =>
        id == ServerId ? TimeZoneInfo.ConvertTime(nowLocal.ToUniversalTime() + ServerClock.Offset, ServerZone) : nowLocal;

    public static UIElement Body(string id, LocalizationManager loc)
    {
        string label = loc[id == ServerId ? "Hub.Dash.ClockServer" : "Hub.Dash.ClockLocal"];
        DateTime time = TimeOf(id, DateTime.Now);
        var name = new TextBlock { Text = label, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        var clock = new TextBlock { Text = time.ToString("HH:mm:ss"), FontSize = 40, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
        clock.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(name);
        stack.Children.Add(clock);
        // the content grows and shrinks with the place of the widget
        return new Viewbox { Stretch = System.Windows.Media.Stretch.Uniform, Child = stack };
    }
}
