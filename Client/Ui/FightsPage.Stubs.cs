using System.Windows;
using System.Windows.Controls;
using AionDPS.History;

namespace AionDPS.Ui;

internal sealed partial class FightsPage
{
    private void RenderReplay(FightModel m) => _replayPlace.Child = new Border { Height = UnderDoors };

    private void StopReplay()
    {
    }
}
