namespace AionDPS.Ui;

public partial class AppCore
{
    /// <summary>The target list of the live meter (never shown): "All" and the targets seen this session. A choice sets the target the meter counts against; the boss follow
    /// sets it too, and the live meter widget shows what it chose.</summary>
    internal readonly System.Windows.Controls.ComboBox MobBossFilter = new() { SelectedIndex = -1 };

    /// <summary>Called once in the constructor: the first entry (All targets, the text comes from the language files) and the listener.</summary>
    internal void BuildTargetFilter()
    {
        var all = new System.Windows.Controls.ComboBoxItem();
        System.Windows.Data.BindingOperations.SetBinding(all, System.Windows.Controls.ContentControl.ContentProperty,
            new System.Windows.Data.Binding("[Main.FilterAllTargets]") { Source = LocalizationManager.Instance, Mode = System.Windows.Data.BindingMode.OneWay });
        MobBossFilter.Items.Add(all);
        MobBossFilter.SelectedIndex = 0;
        MobBossFilter.SelectionChanged += TargetPicker.OnMobBossFilterChanged;
    }
}
