using System.Windows;
using System.Windows.Controls;

namespace AionDPS.Ui;

/// <summary>
/// The page of one tool under Settings > Tools of the new interface: the switch that takes the tool out of the menus, then the tool's own settings (the same cards as the
/// Configuration tab of the tool). A tool with nothing more to set says so.
/// </summary>
public static class ToolSettingsPage
{
    /// <summary>Whether the tool has settings of its own to show (the others get no Settings tab: it would only say there is nothing to set).</summary>
    public static bool HasSettings(string tool) => tool is "timetable" or "boss" or "combat" or "network" or "stream" or "craft" or "petmap" or "petmap.pets" or "petmap.gather" or "combat.pvp" or "combat.cast" or "combat.target";

    public static ToolPage Build(string tool, Action<MeterSettings> applied, Func<string, UIElement?> panelOf, Func<UIElement?> craftConfig, Action? cleanupExtra)
    {
        if (tool is "petmap.pets" or "petmap.gather")
        {
            return PanelTab(panelOf(tool == "petmap.pets" ? "PanelPets" : "PanelGather"), () => cleanupExtra?.Invoke());
        }

        if (tool is "combat.cast" or "combat.target")
        {
            // one overlay's part of the combat page (the gear of the boss cast bar / of the target of the target)
            return new ToolPage { Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new StackPanel { Margin = new Thickness(14, 10, 14, 14), Children = { ToolConfigs.Combat(applied, tool == "combat.cast" ? "cast" : "target") } } }, Cleanup = cleanupExtra };
        }

        if (tool == "combat.pvp")
        {
            return new ToolPage { Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new StackPanel { Margin = new Thickness(14, 10, 14, 14), Children = { ToolConfigs.PvpAlerts(applied) } } }, Cleanup = cleanupExtra };
        }

        var loc = LocalizationManager.Instance;
        var c = new ConfigControls(applied);
        string nameKey = ToolSwitch.All.First(t => t.Id == tool).NameKey, descKey = ToolSwitch.All.First(t => t.Id == tool).DescKey;
        var stack = new StackPanel { Margin = new Thickness(14, 10, 14, 14) };
        UIElement? more = tool switch
        {
            "timetable" => ToolConfigs.Timetable(applied),
            "boss" => ToolConfigs.Boss(applied),
            "combat" => ToolConfigs.Combat(applied),
            "network" => null, // which lines show is picked on the page itself, with the switches in front of the names
            "stream" => ToolConfigs.Stream(applied),
            "craft" => craftConfig(),
            "petmap" => ToolConfigs.PetMap(applied), // the pets and the gathering have their own tabs
            _ => null,
        };
        if (more is not null)
        {
            stack.Children.Add(more);
        }
        else
        {
            stack.Children.Add(ConfigControls.Note(loc["Settings.Tool.NoMore"]));
        }

        return new ToolPage { Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stack }, Cleanup = cleanupExtra };
    }

    /// <summary>A page of the interactive map that is a panel of the settings window (the pets, the gathering), as a tab of its own.</summary>
    public static ToolPage PanelTab(UIElement? body, Action cleanup)
    {
        var stack = new StackPanel { Margin = new Thickness(14, 10, 14, 14) };
        if (body is not null)
        {
            stack.Children.Add(body);
        }

        return new ToolPage { Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stack }, Cleanup = cleanup };
    }
}
