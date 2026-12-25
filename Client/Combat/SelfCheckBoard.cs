using AionDPS.Ui;

namespace AionDPS.Combat;

/// <summary>The size of the dashboard's widgets when the window changes: an arranged dashboard keeps its size, a delivered one follows the window.</summary>
public static class SelfCheckBoard
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Dashboard: size of the widgets when the window changes:");
        double[] kept = new[] { 1600.0, 1121, 1050, 600 }.Select(view => DashboardBoard.Factor(view, 1121, 1121, 0.7, false)).ToArray();
        bool arranged = kept.All(f => f == 1);
        Console.WriteLine($"  -> an arranged dashboard keeps its size, wider or narrower ({string.Join(" ", kept)}): {arranged}");

        double Ours(double view) => DashboardBoard.Factor(view, 1260, 1260, 0.7, true);
        bool delivered = Ours(1600) > 1.2 && Ours(1260) == 1 && Ours(1000) is < 1 and > 0.7 && Ours(300) == 0.7;
        Console.WriteLine($"  -> one that stands as delivered follows the window, down to 0.7: {delivered}");
        return arranged && delivered;
    }
}
