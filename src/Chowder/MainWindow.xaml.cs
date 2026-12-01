using System.ComponentModel;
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
        _app.Watcher.Changed += Refresh;
        _loading = false;
        Refresh();
    }

    private void Refresh()
    {
        var w = _app.Watcher;
        var s = _app.Settings;

        var (headline, detail) = Status.Describe(w, s);
        Headline.Text = headline;
        Detail.Text = detail;

        LidValue.Text = Status.Lid(w);
        PowerValue.Text = Status.Power(w);
        var names = w.ExternalDisplays.Select(d => d.Name).ToList();
        DisplayList.ItemsSource = names.Count > 0 ? names : new[] { "None connected" };

        if (EnabledSwitch.IsChecked != s.Enabled) EnabledSwitch.IsChecked = s.Enabled;
    }

    private void EnabledSwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.SetEnabled(EnabledSwitch.IsChecked == true);
        Refresh();
    }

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

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Settings.LogPath))
            Process.Start(new ProcessStartInfo(Settings.LogPath) { UseShellExecute = true });
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Closing the window only hides it; Chowder keeps running in the tray.
        if (!_app.IsQuitting)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(System.EventArgs e)
    {
        _app.Watcher.Changed -= Refresh;
        base.OnClosed(e);
    }
}
