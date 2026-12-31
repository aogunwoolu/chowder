using System;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Chowder;

public partial class App : Application
{
    private const string InstanceMutexName = @"Local\Chowder.SingleInstance";
    private const string ShowEventName = @"Local\Chowder.Show";
    private const string QuitEventName = @"Local\Chowder.Quit";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _window;
    private TrayFlyout? _flyout;
    private DateTime _flyoutClosedAt;

    public Settings Settings { get; private set; } = new();
    public Watcher Watcher { get; private set; } = null!;
    public bool IsQuitting { get; private set; }

    public static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        FitToScreen.Start();

        _instanceMutex = new Mutex(true, InstanceMutexName, out var firstInstance);
        if (!firstInstance)
        {
            // Already running: ask that copy to show its window, then leave.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var listener = new Thread(() =>
        {
            while (_showEvent.WaitOne())
                Dispatcher.BeginInvoke(ShowWindow);
        }) { IsBackground = true };
        listener.Start();

        // Buffet sets this to restart Chowder after an update, or before removing it. Quitting this way
        // still hands the lid back to Windows, which ending the process wouldn't.
        var quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        new Thread(() => { if (quitEvent.WaitOne()) Dispatcher.BeginInvoke(Quit); }) { IsBackground = true }.Start();

        // If Chowder crashes, hand the lid back first: otherwise closing it would never sleep the laptop again.
        AppDomain.CurrentDomain.UnhandledException += (_, args) => OnCrash(args.ExceptionObject);
        DispatcherUnhandledException += (_, args) => OnCrash(args.Exception);

        Settings = Settings.Load();
        LidAction.Apply(Settings);
        StartupEntry.Set(Settings.StartWithWindows);

        Watcher = new Watcher(Settings);
        Watcher.Log(Settings.Enabled ? "Started. Clamshell mode is on." : "Started. Clamshell mode is off.");
        Watcher.Changed += UpdateTray;
        Watcher.KeepAwakeChanged += () =>
        {
            LidAction.Apply(Settings, Watcher.KeepAwakeActive);
            UpdateTray();
            SettingsChanged?.Invoke();
        };
        Watcher.PowerSchemeChanged += () => LidAction.Apply(Settings, Watcher.KeepAwakeActive);
        Watcher.Notify += (title, text) => _tray?.ShowBalloonTip(8000, title, text, Forms.ToolTipIcon.None);
        ScheduleUpdateChecks();

        Palette.Apply(Resources);
        CreateTray();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            Palette.Apply(Resources);
            UpdateTray();
        });

#if DEBUG
        // Development aid: CHOWDER_PREVIEW_FLYOUT=1 opens the tray menu near the bottom-right corner on launch.
        if (Environment.GetEnvironmentVariable("CHOWDER_PREVIEW_FLYOUT") == "1")
        {
            var area = Forms.Screen.PrimaryScreen!.WorkingArea;
            ToggleFlyout(new System.Drawing.Point(area.Right - 120, area.Bottom));
            return;
        }
#endif
        if (!StorePackage.StartedAtSignIn(e.Args))
        {
            ShowWindow();
        }
        else
        {
            // Started at login straight into the tray: give back start-up memory once things settle.
            var settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            settle.Tick += (_, _) => { settle.Stop(); TrimMemory(); };
            settle.Start();
        }
    }

    /// <summary>Raised when settings change from anywhere (window, tray, or the laptop's right-click menu).</summary>
    public event Action? SettingsChanged;

    public void SetEnabled(bool enabled)
    {
        if (Settings.Enabled == enabled) return;
        Settings.Enabled = enabled;
        Settings.Save();
        LidAction.Apply(Settings, Watcher.KeepAwakeActive);
        Watcher.Log(enabled ? "Clamshell mode turned on." : "Clamshell mode turned off.");
        Watcher.Evaluate();
        UpdateTray();
        SettingsChanged?.Invoke();
    }

    public void SaveSettings()
    {
        Settings.Save();
        LidAction.Apply(Settings, Watcher.KeepAwakeActive);
        StartupEntry.Set(Settings.StartWithWindows);
        Watcher.Evaluate();
        SettingsChanged?.Invoke();
    }

    // Updates

    public UpdateInfo? Update { get; private set; }

    private void ScheduleUpdateChecks()
    {
        // First check shortly after start, then look again every few hours (it only goes online once a day).
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(6);
            await CheckForUpdateIfDue();
        };
        timer.Start();
    }

    private async System.Threading.Tasks.Task CheckForUpdateIfDue()
    {
        // The Store keeps its copy up to date.
        if (StorePackage.IsStoreBuild || !Settings.CheckForUpdates || DateTime.Now - Settings.LastUpdateCheck < TimeSpan.FromHours(20)) return;
        // Buffet is keeping Chowder up to date, so there's nothing for Chowder to say about it.
        if (UpdateChecker.BuffetKeepsUpdated()) { Update = null; return; }
        Settings.LastUpdateCheck = DateTime.Now;
        Settings.Save();

        var found = await UpdateChecker.CheckAsync();
        if (found is null || found.Version == Update?.Version) return;
        Update = found;
        Watcher.Log($"Chowder {found.Version} is available.");
        _tray?.ShowBalloonTip(8000, "Chowder update", $"Version {found.Version} is available. Open Chowder to get it.", Forms.ToolTipIcon.None);
        SettingsChanged?.Invoke();
    }

    public void OpenUrl(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    private void CreateTray()
    {
        _tray = new Forms.NotifyIcon { Visible = true };
        // Left or right click opens Chowder's own menu; double-click opens the full window.
        _tray.MouseUp += (_, args) =>
        {
            if (args.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
                ToggleFlyout(Forms.Cursor.Position);
        };
        _tray.MouseDoubleClick += (_, _) => { _flyout?.Close(); ShowWindow(); };
        UpdateTray();
    }

    private void ToggleFlyout(System.Drawing.Point at)
    {
        if (_flyout is not null) { _flyout.Close(); return; }
        // Clicking the tray icon while the menu is open first closes it (it loses focus); don't reopen it straight away.
        if ((DateTime.UtcNow - _flyoutClosedAt).TotalMilliseconds < 300) return;

        _flyout = new TrayFlyout(at);
        _flyout.Closed += (_, _) =>
        {
            _flyout = null;
            _flyoutClosedAt = DateTime.UtcNow;
            if (_window is null && !IsQuitting)
                Dispatcher.BeginInvoke(TrimMemory, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        };
        _flyout.Show();
    }

    private void UpdateTray()
    {
        if (_tray is null) return;
        // Only touch the tray when something changed; every update makes the shell redraw the icon.
        var icon = IconStore.Tray(Settings.Enabled);
        if (!ReferenceEquals(_tray.Icon, icon)) _tray.Icon = icon;
        var text = Truncate($"Chowder: {Status.Short(Watcher, Settings)}", 127);
        if (_tray.Text != text) _tray.Text = text;
    }

    public void OpenMainWindow() => ShowWindow();

    private void ShowWindow()
    {
        if (_window is null)
        {
            _window = new MainWindow();
            _window.Closed += (_, _) =>
            {
                _window = null;
                if (!IsQuitting) Dispatcher.BeginInvoke(TrimMemory, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };
        }
        if (!_window.IsVisible) _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void Quit()
    {
        IsQuitting = true;
        _flyout?.Close();
        _window?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (Watcher is not null)
        {
            // Hand the lid back to Windows so closing it sleeps the laptop while Chowder isn't running.
            LidAction.Restore(Settings);
            Watcher.Log("Quit. Closing the lid does what Windows is set to do again.");
            Watcher.Dispose();
        }
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static int _crashed;

    private void OnCrash(object error)
    {
        if (Interlocked.Exchange(ref _crashed, 1) == 1) return;
        try { LidAction.Restore(Settings); } catch { }
        try { Watcher?.Log($"Chowder stopped after an error. Closing the lid does what Windows is set to do again. {error}"); } catch { }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    /// <summary>After the window closes, hand unused memory back to Windows so the tray app stays small.</summary>
    private static void TrimMemory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        SetProcessWorkingSetSize(self.Handle, -1, -1);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint min, nint max);
}
