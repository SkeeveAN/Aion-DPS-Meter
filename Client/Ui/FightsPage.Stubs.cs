using System.Windows;
using System.Windows.Controls;
using AionDPS.History;

namespace AionDPS.Ui;

internal sealed partial class FightsPage
{
    private FrameworkElement RotationTab(FightModel m, FightPlayer p, double height) => TabHead(m, p);

    private FrameworkElement BuffsTab(FightModel m, FightPlayer p, double height) => TabHead(m, p);

    private FrameworkElement PlayerTab(FightModel m, FightPlayer p, double height) => TabHead(m, p);

    private void RenderReplay(FightModel m) => _replayPlace.Child = new Border { Height = UnderDoors };

    private void StopReplay()
    {
    }
}
