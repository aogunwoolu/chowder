using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Chowder;

public partial class MainWindow : Window
{
    private readonly App _app = App.Current;
    private bool _syncing = true;
    private string _lastDisplays = "";

    public MainWindow()
    {
        InitializeComponent();

        var s = _app.Settings;
        EnabledSwitch.IsChecked = s.Enabled;
        BatterySwitch.IsChecked = s.AllowOnBattery;
        StartupSwitch.IsChecked = s.StartWithWindows;
        UpdatesSwitch.IsChecked = s.CheckForUpdates;
        // The Store keeps its copy up to date: hide the switch and the divider above it.
        if (StorePackage.IsStoreBuild && UpdatesSwitch.Parent is System.Windows.Controls.Grid row && row.Parent is System.Windows.Controls.Panel list)
        {
            var i = list.Children.IndexOf(row);
            row.Visibility = Visibility.Collapsed;
            if (i > 0) list.Children[i - 1].Visibility = Visibility.Collapsed;
        }
        Select(DelayBox, s.GraceSeconds, fallback: 1);
        Select(GuardBox, s.BatteryGuardPercent, fallback: 2);

        RecentList.ItemsSource = _app.Watcher.Recent;
        Laptop.SetLidOpen(LidLooksOpen(_app.Watcher));
        VersionText.Text = $"Chowder {UpdateChecker.Current}";

        _app.Watcher.Changed += Refresh;
        _app.SettingsChanged += Refresh;
        EnabledSwitch.IsEnabled = Native.HasLid;
        // Changing what wakes the laptop needs administrator permission, which Store apps can't ask for.
        if (StorePackage.IsStoreBuild) WakeLabel.Visibility = WakeGroup.Visibility = Visibility.Collapsed;
        else Loaded += async (_, _) => await LoadWakeDevices();
        _syncing = false;
        Refresh();
    }

    private void Refresh()
    {
        _syncing = true;
        var w = _app.Watcher;
        var s = _app.Settings;

        var (headline, detail) = Status.Describe(w, s);
        SetText(Headline, headline);
        SetText(Detail, detail);
        SetText(LidValue, Status.Lid(w));
        SetText(PowerValue, Status.Power(w));
        var caption = Status.Short(w, s);
        SetText(CanvasCaption, caption.Length > 0 ? char.ToUpper(caption[0]) + caption[1..] : caption);

        // Only rebuild the display list when it actually changes.
        var names = w.ExternalDisplays.Select(d => d.Name).ToList();
        var key = string.Join("|", names);
        if (key != _lastDisplays || DisplayList.ItemsSource is null)
        {
            _lastDisplays = key;
            DisplayList.ItemsSource = names.Count > 0 ? names : new[] { "None connected" };
        }

        if (EnabledSwitch.IsChecked != s.Enabled) EnabledSwitch.IsChecked = s.Enabled;

        // Keep awake: show the time it ends, and reset the picker when it finishes.
        if (w.KeepAwakeActive)
        {
            SetText(KeepAwakeHint, $"{Status.KeepAwakeText(w)}. Pick Off to stop early.");
            // Started from the tray or the laptop's menu: show the real choice, so picking Off is a change.
            var tag = w.KeepAwakeDuration is { } d ? (int)d.TotalMinutes : -1;
            if (TagOf(KeepAwakeBox) != tag) Select(KeepAwakeBox, tag, fallback: 0);
        }
        else
        {
            SetText(KeepAwakeHint, "Stay on with the lid closed even with nothing connected, for downloads or calls. Don't put the laptop in a bag while this is on.");
            if (KeepAwakeBox.SelectedIndex != 0) KeepAwakeBox.SelectedIndex = 0;
        }

        UpdateText.Text = _app.Update is { } u ? $"  Version {u.Version} is available" : "";
        UpdateLink.IsEnabled = _app.Update is not null;

        Laptop.SetLidOpen(LidLooksOpen(w));
        _syncing = false;
    }

    private static bool LidLooksOpen(Watcher w)
    {
#if DEBUG
        // Development aid: CHOWDER_PREVIEW_LID=open|closed overrides the real lid in Debug builds.
        var preview = Environment.GetEnvironmentVariable("CHOWDER_PREVIEW_LID");
        if (preview is "open") return true;
        if (preview is "closed") return false;
#endif
        return w.Lid != LidState.Closed;
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    private static void Select(ComboBox box, int value, int fallback) =>
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => int.Parse((string)i.Tag) == value) ?? box.Items[fallback];

    private static int TagOf(ComboBox box) => box.SelectedItem is ComboBoxItem item ? int.Parse((string)item.Tag) : 0;

    // Handlers

    private void EnabledSwitch_Click(object sender, RoutedEventArgs e) => _app.SetEnabled(EnabledSwitch.IsChecked == true);

    private void SettingSwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.Settings.AllowOnBattery = BatterySwitch.IsChecked == true;
        _app.Settings.StartWithWindows = StartupSwitch.IsChecked == true;
        _app.Settings.CheckForUpdates = UpdatesSwitch.IsChecked == true;
        _app.SaveSettings();
    }

    private void DelayBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _app.Settings.GraceSeconds = TagOf(DelayBox);
        _app.SaveSettings();
    }

    private void GuardBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _app.Settings.BatteryGuardPercent = TagOf(GuardBox);
        _app.SaveSettings();
    }

    private void KeepAwakeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var minutes = TagOf(KeepAwakeBox);
        if (minutes == 0) _app.Watcher.StopKeepAwake();
        else _app.Watcher.StartKeepAwake(minutes < 0 ? null : TimeSpan.FromMinutes(minutes));
    }

    private async System.Threading.Tasks.Task LoadWakeDevices()
    {
        WakeStatus.Text = "Looking for keyboards and mice";
        WakeStatus.Visibility = Visibility.Visible;
        var devices = await WakeDevices.LoadAsync();
        WakeList.ItemsSource = devices;
        if (devices.Count == 0)
            WakeStatus.Text = "No keyboards or mice that can wake this laptop were found. Plug in the dock and reopen this window.";
        else
            WakeStatus.Visibility = Visibility.Collapsed;
    }

    private async void WakeSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box || box.Tag is not WakeDevice device) return;
        var want = box.IsChecked == true;
        box.IsEnabled = false;
        var ok = await WakeDevices.SetAsync(device.Name, want);
        if (ok)
        {
            device.CanWake = want;
            _app.Watcher.Log(want ? $"{device.Name} can now wake the laptop." : $"{device.Name} can no longer wake the laptop.");
        }
        box.IsChecked = device.CanWake; // put it back if the change was refused
        box.IsEnabled = true;
    }

    private void LaptopMenu_Opened(object sender, RoutedEventArgs e)
    {
        KeepAwakeItem.IsChecked = _app.Settings.Enabled;
        HourItem.IsChecked = _app.Watcher.KeepAwakeActive;
        HourItem.Header = _app.Watcher.KeepAwakeActive ? $"Stop keeping awake ({Status.KeepAwakeText(_app.Watcher).ToLowerInvariant()})" : "Keep awake for 1 hour";
    }

    private void HourItem_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Watcher.KeepAwakeActive) _app.Watcher.StopKeepAwake();
        else _app.Watcher.StartKeepAwake(TimeSpan.FromHours(1));
    }

    private void KeepAwakeItem_Click(object sender, RoutedEventArgs e) => _app.SetEnabled(KeepAwakeItem.IsChecked);

    private void ResetView_Click(object sender, RoutedEventArgs e) => Laptop.ResetView();

    private void UpdateLink_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Update is { } u) _app.OpenUrl(u.Url);
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Settings.LogPath))
            Process.Start(new ProcessStartInfo(Settings.LogPath) { UseShellExecute = true });
    }

    // Closing the window really closes it (Chowder keeps running in the tray) so its memory can be released.
    protected override void OnClosed(EventArgs e)
    {
        _app.Watcher.Changed -= Refresh;
        _app.SettingsChanged -= Refresh;
        base.OnClosed(e);
    }
}
