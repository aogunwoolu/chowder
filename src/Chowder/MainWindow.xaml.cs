using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Chowder;

public partial class MainWindow : Window
{
    private readonly App _app = App.Current;
    private bool _loading = true;
    private string _lastDisplays = "";

    public MainWindow()
    {
        InitializeComponent();

        var s = _app.Settings;
        EnabledSwitch.IsChecked = s.Enabled;
        BatterySwitch.IsChecked = s.AllowOnBattery;
        StartupSwitch.IsChecked = s.StartWithWindows;
        DelayBox.SelectedItem = DelayBox.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(i => int.Parse((string)i.Tag) == s.GraceSeconds) ?? DelayBox.Items[1];

        RecentList.ItemsSource = _app.Watcher.Recent;
        Laptop.SetLidOpen(LidLooksOpen(_app.Watcher));

        _app.Watcher.Changed += Refresh;
        _app.SettingsChanged += Refresh;
        _loading = false;
        Refresh();
    }

    private void Refresh()
    {
        var w = _app.Watcher;
        var s = _app.Settings;

        var (headline, detail) = Status.Describe(w, s);
        SetText(Headline, headline);
        SetText(Detail, detail);
        SetText(LidValue, Status.Lid(w));
        SetText(PowerValue, Status.Power(w));
        SetText(CanvasCaption, Status.Short(w, s) is var c && c.Length > 0 ? char.ToUpper(c[0]) + c[1..] : c);

        // Only rebuild the display list when it actually changes.
        var names = w.ExternalDisplays.Select(d => d.Name).ToList();
        var key = string.Join("|", names);
        if (key != _lastDisplays || DisplayList.ItemsSource is null)
        {
            _lastDisplays = key;
            DisplayList.ItemsSource = names.Count > 0 ? names : new[] { "None connected" };
        }

        if (EnabledSwitch.IsChecked != s.Enabled) EnabledSwitch.IsChecked = s.Enabled;
        Laptop.SetLidOpen(LidLooksOpen(w));
    }

    private static bool LidLooksOpen(Watcher w)
    {
#if DEBUG
        // Development aid: CHOWDER_PREVIEW_LID=open|closed overrides the real lid in Debug builds.
        var preview = System.Environment.GetEnvironmentVariable("CHOWDER_PREVIEW_LID");
        if (preview is "open") return true;
        if (preview is "closed") return false;
#endif
        return w.Lid != LidState.Closed;
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    private void EnabledSwitch_Click(object sender, RoutedEventArgs e) => _app.SetEnabled(EnabledSwitch.IsChecked == true);

    private void SettingSwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.Settings.AllowOnBattery = BatterySwitch.IsChecked == true;
        _app.Settings.StartWithWindows = StartupSwitch.IsChecked == true;
        _app.SaveSettings();
        Refresh();
    }

    private void DelayBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || DelayBox.SelectedItem is not ComboBoxItem item) return;
        _app.Settings.GraceSeconds = int.Parse((string)item.Tag);
        _app.SaveSettings();
        Refresh();
    }

    private void LaptopMenu_Opened(object sender, RoutedEventArgs e) => KeepAwakeItem.IsChecked = _app.Settings.Enabled;

    private void KeepAwakeItem_Click(object sender, RoutedEventArgs e) => _app.SetEnabled(KeepAwakeItem.IsChecked);

    private void ResetView_Click(object sender, RoutedEventArgs e) => Laptop.ResetView();

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Settings.LogPath))
            Process.Start(new ProcessStartInfo(Settings.LogPath) { UseShellExecute = true });
    }

    // Closing the window really closes it (Chowder keeps running in the tray) so its memory can be released.
    protected override void OnClosed(System.EventArgs e)
    {
        _app.Watcher.Changed -= Refresh;
        _app.SettingsChanged -= Refresh;
        base.OnClosed(e);
    }
}
