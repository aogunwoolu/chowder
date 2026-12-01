using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Chowder;

public enum LidState { Unknown, Open, Closed }

public sealed record LogEntry(DateTime Time, string Text)
{
    public string TimeText => Time.Date == DateTime.Today ? Time.ToString("HH:mm") : Time.ToString("d MMM");
}

/// <summary>
/// Watches the lid, the connected displays and the power source, and puts the laptop to sleep
/// when the lid is closed with nothing to show on.
/// </summary>
public sealed class Watcher : IDisposable
{
    private readonly Settings _settings;
    private readonly HwndSource _messageWindow;
    private readonly IntPtr _lidNotification;
    private readonly DispatcherTimer _timer;
    private DateTime? _closedWithoutDisplaySince;
    private bool _sleeping;

    public LidState Lid { get; private set; } = LidState.Unknown;
    public IReadOnlyList<DisplayInfo> Displays { get; private set; } = Array.Empty<DisplayInfo>();
    public IEnumerable<DisplayInfo> ExternalDisplays => Displays.Where(d => !d.IsInternal);
    public int ExternalCount => ExternalDisplays.Count();
    public bool OnBattery => SystemParameters.PowerLineStatus == PowerLineStatus.Offline;
    public int BatteryPercent => (int)Math.Round(System.Windows.Forms.SystemInformation.PowerStatus.BatteryLifePercent * 100);
    public ObservableCollection<LogEntry> Recent { get; } = new();

    /// <summary>Seconds left before sleeping, or null when no countdown is running.</summary>
    public int? SecondsUntilSleep =>
        _closedWithoutDisplaySince is { } since
            ? Math.Max(0, _settings.GraceSeconds - (int)(DateTime.Now - since).TotalSeconds)
            : null;

    public event Action? Changed;

    public Watcher(Settings settings)
    {
        _settings = settings;

        // A hidden window to receive lid and display-change notifications.
        _messageWindow = new HwndSource(new HwndSourceParameters("ChowderMessages") { Width = 0, Height = 0, WindowStyle = 0 });
        _messageWindow.AddHook(WndProc);
        var lidGuid = Native.GUID_LIDSWITCH_STATE_CHANGE;
        _lidNotification = Native.RegisterPowerSettingNotification(_messageWindow.Handle, ref lidGuid, 0);

        Displays = DisplayProbe.GetActive();

        // Polling backs up the notifications; some docks change displays without a clean broadcast.
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Evaluate();
        _timer.Start();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_POWERBROADCAST && wParam.ToInt32() == Native.PBT_POWERSETTINGCHANGE)
        {
            var setting = Marshal.PtrToStructure<Native.POWERBROADCAST_SETTING>(lParam);
            if (setting.PowerSetting == Native.GUID_LIDSWITCH_STATE_CHANGE)
                OnLidChanged(setting.Data == 0 ? LidState.Closed : LidState.Open);
        }
        else if (msg == Native.WM_DISPLAYCHANGE)
        {
            Evaluate();
        }
        return IntPtr.Zero;
    }

    private void OnLidChanged(LidState state)
    {
        var first = Lid == LidState.Unknown;
        Lid = state;
        RefreshDisplays(log: false);
        if (first) { Changed?.Invoke(); return; } // Windows reports the current state on registration.

        if (state == LidState.Open)
            Log("Lid opened.");
        else if (!_settings.Enabled)
            Log("Lid closed. Clamshell mode is off, so Windows handles it.");
        else if (ExternalCount > 0)
            Log($"Lid closed with {Plural(ExternalCount, "display")}. Stayed awake.");
        else
            Log("Lid closed with no display connected.");

        Evaluate();
    }

    private void Evaluate()
    {
        if (_sleeping) return;
        RefreshDisplays(log: true);

        var shouldCount = _settings.Enabled && Lid == LidState.Closed && ExternalCount == 0;
        if (!shouldCount)
        {
            _closedWithoutDisplaySince = null;
        }
        else
        {
            _closedWithoutDisplaySince ??= DateTime.Now;
            if (SecondsUntilSleep == 0) SleepNow();
        }
        Changed?.Invoke();
    }

    private void RefreshDisplays(bool log)
    {
        var now = DisplayProbe.GetActive();
        if (log)
        {
            var before = ExternalDisplays.Select(d => d.Name).ToList();
            var after = now.Where(d => !d.IsInternal).Select(d => d.Name).ToList();
            foreach (var added in after.Except(before)) Log($"{added} connected.");
            foreach (var removed in before.Except(after)) Log($"{removed} disconnected.");
        }
        Displays = now;
    }

    private async void SleepNow()
    {
        _sleeping = true;
        _closedWithoutDisplaySince = null;
        Log($"Went to sleep: lid closed with no display for {_settings.GraceSeconds} s.");
        Changed?.Invoke();

        // SetSuspendState only returns once the laptop wakes up again.
        await Task.Run(() => Native.SetSuspendState(false, false, false));

        Log("Woke up.");
        _sleeping = false;
        Evaluate();
    }

    public void Log(string text)
    {
        var entry = new LogEntry(DateTime.Now, text);
        Recent.Insert(0, entry);
        while (Recent.Count > 40) Recent.RemoveAt(Recent.Count - 1);

        try
        {
            var path = Settings.LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
            File.AppendAllText(path, $"{entry.Time:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}");
        }
        catch
        {
            // Logging is best effort.
        }
    }

    public static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    public void Dispose()
    {
        _timer.Stop();
        if (_lidNotification != IntPtr.Zero) Native.UnregisterPowerSettingNotification(_lidNotification);
        _messageWindow.Dispose();
    }
}
