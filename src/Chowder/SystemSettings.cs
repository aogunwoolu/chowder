using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Chowder;

public sealed class Settings
{
    public bool Enabled { get; set; } = true;
    public int GraceSeconds { get; set; } = 10;
    public bool AllowOnBattery { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;

    /// <summary>With the lid closed on battery, sleep at this charge level. 0 turns the guard off.</summary>
    public int BatteryGuardPercent { get; set; } = 10;

    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Chowder");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    public static string LogPath => Path.Combine(Folder, "chowder.log");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch
        {
            // A broken settings file shouldn't stop the app. Fall back to defaults.
        }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // A locked or read-only file (antivirus, sync tools) shouldn't take the app down; the change still applies.
        }
    }
}

/// <summary>
/// Windows' own "when I close the lid" setting. Chowder sets it to "Do nothing" while it is in charge,
/// and puts it back to "Sleep" when clamshell mode is off or the app quits.
/// </summary>
public static class LidAction
{
    private const string ButtonsSubgroup = "4f971e89-eebd-4455-a8de-9e59040e7347";
    private const string LidCloseSetting = "5ca83367-6e45-459f-a27b-476b1d01c936";
    private const int DoNothing = 0;
    private const int Sleep = 1;

    /// <param name="keepAwake">True while a "keep awake" timer is running; that overrides the lid on battery too.</param>
    public static void Apply(Settings settings, bool keepAwake = false)
    {
        var takeOver = settings.Enabled || keepAwake;
        Write("/setacvalueindex", takeOver ? DoNothing : Sleep);
        Write("/setdcvalueindex", takeOver && (settings.AllowOnBattery || keepAwake) ? DoNothing : Sleep);
        PowerCfg("/setactive SCHEME_CURRENT");
    }

    public static void Restore()
    {
        Write("/setacvalueindex", Sleep);
        Write("/setdcvalueindex", Sleep);
        PowerCfg("/setactive SCHEME_CURRENT");
    }

    private static void Write(string verb, int value) =>
        PowerCfg($"{verb} SCHEME_CURRENT {ButtonsSubgroup} {LidCloseSetting} {value}");

    private static void PowerCfg(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powercfg.exe", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
            p?.WaitForExit(5000);
        }
        catch
        {
            // powercfg ships with Windows; if it fails there is nothing more useful to do here.
        }
    }
}

public static class StartupEntry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Chowder";

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;
        if (enabled && Environment.ProcessPath is { } exe)
            key.SetValue(ValueName, $"\"{exe}\" --background");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
