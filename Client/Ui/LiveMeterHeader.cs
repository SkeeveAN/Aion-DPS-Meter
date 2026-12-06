using System.Windows.Controls;

namespace AionDPS.Ui;

/// <summary>The texts over the rows of the live meter: what is fought, how long it ran, the mode, and the names of the three number columns. The meter fills them with every
/// refresh; the live meter widget (in the interface and over the game) shows them through a binding.</summary>
internal sealed class LiveMeterHeader
{
    public readonly TextBlock Target = new();
    /// <summary>The instance (zone) the character is in now; empty when it is not known.</summary>
    public readonly TextBlock Instance = new();
    public readonly TextBlock Time = new();
    public readonly TextBlock Mode = new();
    public readonly TextBlock Rate = new() { Text = "DPS" };
    public readonly TextBlock Share = new() { Text = "%" };
    public readonly TextBlock Total = new();
}
