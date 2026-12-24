using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Chowder;

/// <summary>
/// The menu that opens from the tray icon. Created on demand and closed (not hidden) when it loses focus,
/// so it costs nothing while you're not looking at it.
/// </summary>
public partial class TrayFlyout : Window
{
    private readonly App _app = App.Current;
    private readonly System.Drawing.Point _anchor; // cursor position in physical pixels

    public TrayFlyout(System.Drawing.Point anchor)
    {
        _anchor = anchor;
        InitializeComponent();
        // Start off-screen; it's moved into place once its height is known.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -10000; Top = -10000;
        Laptop.Scale = 1.75;
        EnabledSwitch.IsEnabled = Native.HasLid;
        Laptop.SetLidOpen(_app.Watcher.Lid != LidState.Closed);
        _app.Watcher.Changed += Refresh;
        _app.SettingsChanged += Refresh;
        Refresh();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Native Windows 11 rounded corners, without the cost of a transparent window.
        var hwnd = new WindowInteropHelper(this).Handle;
        var round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        PlaceNearTray();
        Activate();
    }

    private void PlaceNearTray()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var work = SystemParameters.WorkArea; // device-independent units
        var x = _anchor.X / dpi.DpiScaleX - ActualWidth / 2;
        var y = _anchor.Y / dpi.DpiScaleY - ActualHeight - 12;
        const double margin = 12;
        Left = Math.Clamp(x, work.Left + margin, work.Right - ActualWidth - margin);
        Top = Math.Clamp(y, work.Top + margin, work.Bottom - ActualHeight - margin);
    }

    private void Refresh()
    {
        var w = _app.Watcher;
        var s = _app.Settings;
        var (headline, detail) = Status.Describe(w, s);
        Headline.Text = headline;
        Detail.Text = detail;
        var shortText = Status.Short(w, s);
        Caption.Text = shortText.Length > 0 ? char.ToUpper(shortText[0]) + shortText[1..] : shortText;
        if (EnabledSwitch.IsChecked != s.Enabled) EnabledSwitch.IsChecked = s.Enabled;
        Laptop.SetLidOpen(w.Lid != LidState.Closed);

        KeepAwakeLabel.Text = w.KeepAwakeActive ? "Stop keeping awake" : "Keep awake for 1 hour";
        KeepAwakeNote.Text = w.KeepAwakeActive ? Status.KeepAwakeText(w) : "";

        if (_app.Update is { } u)
        {
            UpdateLabel.Text = $"Get version {u.Version}";
            UpdateRow.Visibility = Visibility.Visible;
        }
    }

    private void EnabledSwitch_Click(object sender, RoutedEventArgs e) => _app.SetEnabled(EnabledSwitch.IsChecked == true);

    private void KeepAwake_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Watcher.KeepAwakeActive) _app.Watcher.StopKeepAwake();
        else _app.Watcher.StartKeepAwake(TimeSpan.FromHours(1));
    }

    private void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Update is { } u) { Close(); _app.OpenUrl(u.Url); }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _app.OpenMainWindow();
    }

    private void Quit_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _app.Quit();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (IsVisible) Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        base.OnKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _app.Watcher.Changed -= Refresh;
        _app.SettingsChanged -= Refresh;
        base.OnClosed(e);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
