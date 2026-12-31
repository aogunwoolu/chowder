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
/// when the lid is closed with nothing to show on, or when the battery gets too low.
/// </summary>
public sealed class Watcher : IDisposable
{
    private readonly Settings _settings;
    private readonly HwndSource _messageWindow;
    private readonly IntPtr _lidNotification;
    private readonly IntPtr _schemeNotification;
    private uint _handBackAction = LidAction.Sleep;
    private readonly DispatcherTimer _timer;
    private DateTime? _closedWithoutDisplaySince;
    private bool _sleeping;
    private bool _batteryWarned;
    private bool? _tookOver;

    /// <summary>After asking Windows to sleep and still being here, wait before asking again. Without this a refusal repeats many times a second.</summary>
    private DateTime _notBefore;
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    /// <summary>
    /// True when a setting or the power source changed with the lid already closed, so that Windows would now sleep
    /// the laptop. Windows only reads its lid setting when the lid closes, so Chowder does the sleeping itself.
    /// </summary>
    public bool HandedBack { get; private set; }

    /// <summary>True when the handed-back countdown ends in hibernation rather than sleep.</summary>
    public bool HandBackHibernates => HandedBack && _handBackAction == LidAction.Hibernate;

    public LidState Lid { get; private set; } = LidState.Unknown;
    public IReadOnlyList<DisplayInfo> Displays { get; private set; } = Array.Empty<DisplayInfo>();
    public IEnumerable<DisplayInfo> ExternalDisplays => Displays.Where(d => !d.IsInternal);
    public int ExternalCount => ExternalDisplays.Count();
    public bool OnBattery => SystemParameters.PowerLineStatus == PowerLineStatus.Offline;

    /// <summary>Battery charge 0-100, or -1 if there's no battery or it can't be read.</summary>
    public int BatteryPercent
    {
        get
        {
            var f = System.Windows.Forms.SystemInformation.PowerStatus.BatteryLifePercent;
            return f is >= 0 and <= 1 ? (int)Math.Round(f * 100) : -1;
        }
    }

    public ObservableCollection<LogEntry> Recent { get; } = new();

    /// <summary>When the current keep-awake period ends; DateTime.MaxValue means "until stopped". Null when off.</summary>
    public DateTime? KeepAwakeUntil { get; private set; }
    public bool KeepAwakeActive => KeepAwakeUntil is { } until && until > DateTime.UtcNow;

    /// <summary>Keep awake ends when the laptop is unplugged, so it can't be left running in a bag.</summary>
    public bool KeepAwakePluggedIn { get; private set; }

    /// <summary>The length picked when keep awake started; null for "until stopped".</summary>
    public TimeSpan? KeepAwakeDuration { get; private set; }

    /// <summary>Seconds left before sleeping, or null when no countdown is running.</summary>
    public int? SecondsUntilSleep =>
        _closedWithoutDisplaySince is { } since
            ? Math.Max(0, _settings.GraceSeconds - (int)(DateTime.UtcNow - since).TotalSeconds)
            : null;

    public event Action? Changed;
    public event Action? KeepAwakeChanged;
    public event Action<string, string>? Notify;

    /// <summary>The user switched power plan; the lid setting has to be applied to the new one.</summary>
    public event Action? PowerSchemeChanged;

    public Watcher(Settings settings)
    {
        _settings = settings;

        // A hidden window to receive lid and display-change notifications.
        _messageWindow = new HwndSource(new HwndSourceParameters("ChowderMessages") { Width = 0, Height = 0, WindowStyle = 0 });
        _messageWindow.AddHook(WndProc);
        var lidGuid = Native.GUID_LIDSWITCH_STATE_CHANGE;
        _lidNotification = Native.RegisterPowerSettingNotification(_messageWindow.Handle, ref lidGuid, 0);
        var schemeGuid = Native.GUID_ACTIVE_POWERSCHEME;
        _schemeNotification = Native.RegisterPowerSettingNotification(_messageWindow.Handle, ref schemeGuid, 0);

        Displays = DisplayProbe.GetActive() ?? Array.Empty<DisplayInfo>();

        // Polling backs up the notifications; some docks change displays without a clean broadcast.
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Evaluate();
        _timer.Start();
    }

    // Keep awake

    /// <param name="duration">How long, or null for "until stopped".</param>
    /// <param name="whilePluggedIn">Stop by itself the moment the laptop is unplugged.</param>
    public void StartKeepAwake(TimeSpan? duration, bool whilePluggedIn = false)
    {
        if (whilePluggedIn && OnBattery)
        {
            Notify?.Invoke("Plug in first", "Chowder keeps the laptop awake while it's plugged in, and it's on battery now.");
            return;
        }
        KeepAwakePluggedIn = whilePluggedIn;
        KeepAwakeUntil = duration is { } d ? DateTime.UtcNow + d : DateTime.MaxValue;
        KeepAwakeDuration = duration;
        Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED);
        Log(duration is { } t
            ? $"Keeping awake until {KeepAwakeUntil?.ToLocalTime():HH:mm}."
            : whilePluggedIn ? "Keeping awake while plugged in." : "Keeping awake until stopped.");
        KeepAwakeChanged?.Invoke();
        Evaluate();
    }

    public void StopKeepAwake(string reason = "Stopped keeping awake.")
    {
        if (KeepAwakeUntil is null) return;
        KeepAwakeUntil = null;
        KeepAwakePluggedIn = false;
        Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
        Log(reason);
        KeepAwakeChanged?.Invoke();
        Evaluate();
    }

    // Events from Windows

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_POWERBROADCAST && wParam.ToInt32() == Native.PBT_POWERSETTINGCHANGE)
        {
            var setting = Marshal.PtrToStructure<Native.POWERBROADCAST_SETTING>(lParam);
            if (setting.PowerSetting == Native.GUID_LIDSWITCH_STATE_CHANGE)
                OnLidChanged(setting.Data == 0 ? LidState.Closed : LidState.Open);
            else if (setting.PowerSetting == Native.GUID_ACTIVE_POWERSCHEME)
                PowerSchemeChanged?.Invoke(); // Applying is a no-op when nothing differs, so this can't loop.
        }
        else if (msg == Native.WM_POWERBROADCAST && wParam.ToInt32() == Native.PBT_APMRESUMEAUTOMATIC && !_sleeping)
        {
            // Windows slept on its own. A countdown from before then would otherwise fire the moment it wakes.
            _closedWithoutDisplaySince = null;
            HandedBack = false;
            _tookOver = null;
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
        _notBefore = default;
        RefreshDisplays(log: false);
        if (first) { Changed?.Invoke(); return; } // Windows reports the current state on registration.

        if (state == LidState.Open)
            Log("Lid opened.");
        else if (KeepAwakeActive)
            Log("Lid closed. Staying awake because keep awake is on.");
        else if (!_settings.Enabled)
            Log("Lid closed. Clamshell mode is off, so Windows handles it.");
        else if (ExternalCount > 0)
            Log($"Lid closed with {Plural(ExternalCount, "display")}. Stayed awake.");
        else
            Log("Lid closed with no display connected.");

        Evaluate();
    }

    // The decision, made once a second and on every lid or display change

    public void Evaluate()
    {
        if (_sleeping) return;
        RefreshDisplays(log: true);

        if (KeepAwakeUntil is { } until && until <= DateTime.UtcNow)
            StopKeepAwake("Keep awake finished.");
        else if (KeepAwakePluggedIn && OnBattery)
        {
            StopKeepAwake("Unplugged, so stopped keeping awake.");
            Notify?.Invoke("Stopped keeping awake", "The laptop was unplugged.");
        }

        if (CheckBattery()) return;

        // What Windows would do if the lid closed now, on this plan and power source.
        var action = Lid == LidState.Closed ? LidAction.Current(OnBattery) : LidAction.DoNothing;
        var takeOver = action == LidAction.DoNothing;
        if (Lid != LidState.Closed || takeOver)
        {
            HandedBack = false;
        }
        else if (_tookOver == true && !HandedBack)
        {
            // Only on a change, never at start-up: Windows leaves a laptop awake that started with the lid closed.
            HandedBack = true;
            _handBackAction = action;
            Log(action == LidAction.Hibernate
                ? "The lid is closed, and closing it now hibernates the laptop."
                : "The lid is closed, and closing it now sleeps the laptop.");
        }
        // Forget it while the lid is open, so closing the lid itself never counts as a change.
        _tookOver = Lid == LidState.Closed ? takeOver : null;

        var shouldCount = Lid == LidState.Closed
                          && (HandedBack || (_settings.Enabled && !KeepAwakeActive && ExternalCount == 0));
        if (!shouldCount)
        {
            _closedWithoutDisplaySince = null;
        }
        else
        {
            _closedWithoutDisplaySince ??= DateTime.UtcNow;
            if (SecondsUntilSleep == 0 && DateTime.UtcNow >= _notBefore)
            {
                if (HandBackHibernates)
                    SleepNow("Hibernated: lid closed, as Windows is set to do.", hibernate: true);
                else
                    SleepNow(HandedBack
                        ? "Went to sleep: lid closed, as Windows is set to do."
                        : $"Went to sleep: lid closed with no display for {_settings.GraceSeconds} s.");
                return;
            }
        }
        Changed?.Invoke();
    }

    /// <summary>Battery guard. Returns true if it put the laptop to sleep.</summary>
    private bool CheckBattery()
    {
        var guard = _settings.BatteryGuardPercent;
        var percent = BatteryPercent;
        var guarding = guard > 0 && Lid == LidState.Closed && OnBattery && percent >= 0
                       && (_settings.Enabled || KeepAwakeActive);
        if (!guarding)
        {
            if (!OnBattery) _batteryWarned = false;
            return false;
        }

        if (percent <= guard)
        {
            if (DateTime.UtcNow < _notBefore) return false;
            SleepNow($"Went to sleep: battery at {percent}% with the lid closed.");
            return true;
        }
        if (percent <= guard + 10 && !_batteryWarned)
        {
            _batteryWarned = true;
            Log($"Battery at {percent}% with the lid closed.");
            Notify?.Invoke("Battery getting low",
                $"{percent}% left. Chowder will put the laptop to sleep at {guard}% unless you plug in.");
        }
        return false;
    }

    private void RefreshDisplays(bool log)
    {
        // Windows sometimes can't answer mid-change. Keep what we knew rather than count it as "unplugged".
        if (DisplayProbe.GetActive() is not { } now) return;
        if (log)
        {
            var before = ExternalDisplays.Select(d => d.Name).ToList();
            var after = now.Where(d => !d.IsInternal).Select(d => d.Name).ToList();
            foreach (var added in after.Except(before)) Log($"{added} connected.");
            foreach (var removed in before.Except(after)) Log($"{removed} disconnected.");
        }
        Displays = now;
    }

    private async void SleepNow(string reason, bool hibernate = false)
    {
        _sleeping = true;
        _closedWithoutDisplaySince = null;
        HandedBack = false;
        _tookOver = null;
        if (KeepAwakeActive) StopKeepAwake("Stopped keeping awake to protect the battery.");
        Log(reason);
        Changed?.Invoke();

        if (Native.ModernStandby && !hibernate)
        {
            // Modern Standby laptops have no S3 sleep to ask for. Turning the screens off with the lid closed is
            // what sends them into standby. The call returns straight away, so there's no "woke up" to wait for.
            Native.SendMessage(_messageWindow.Handle, Native.WM_SYSCOMMAND, Native.SC_MONITORPOWER, 2);
            _sleeping = false;
            _notBefore = DateTime.UtcNow + RetryAfter;
            return;
        }

        // SetSuspendState only returns once the laptop wakes up again, or straight away if Windows refuses.
        var (slept, error) = await Task.Run(() =>
        {
            var ok = Native.SetSuspendState(hibernate, false, false);
            return (ok, ok ? 0 : Marshal.GetLastWin32Error());
        });

        Log(slept ? "Woke up." : $"Windows wouldn't {(hibernate ? "hibernate" : "sleep")} (error {error}).");
        if (!slept) _notBefore = DateTime.UtcNow + RetryAfter;
        _sleeping = false;
        _batteryWarned = false;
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
        if (KeepAwakeUntil is not null) Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
        if (_lidNotification != IntPtr.Zero) Native.UnregisterPowerSettingNotification(_lidNotification);
        if (_schemeNotification != IntPtr.Zero) Native.UnregisterPowerSettingNotification(_schemeNotification);
        _messageWindow.Dispose();
    }
}
