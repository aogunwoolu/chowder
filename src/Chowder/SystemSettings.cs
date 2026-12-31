using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace Chowder;

public sealed class Settings
{
    /// <summary>Clamshell mode. It changes a Windows setting, so the Store build waits for you to turn it on.</summary>
    public bool Enabled { get; set; } = !StorePackage.IsStoreBuild;
    public int GraceSeconds { get; set; } = 10;
    public bool AllowOnBattery { get; set; } = true;
    public bool StartWithWindows { get; set; } = !StorePackage.IsStoreBuild;

    /// <summary>With the lid closed on battery, sleep at this charge level. 0 turns the guard off.</summary>
    public int BatteryGuardPercent { get; set; } = 10;

    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }

    /// <summary>
    /// The lid settings Chowder replaced, by power plan GUID: [plugged in, on battery]. Only present while Chowder
    /// has the plan changed, so after a crash the next start can still put them back.
    /// </summary>
    public Dictionary<string, uint[]> OriginalLid { get; set; } = new();

    private static string Folder => StorePackage.DataFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Chowder"));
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
            // Written whole, then swapped in: a crash halfway mustn't lose the lid settings Chowder has to put back.
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch
        {
            // A locked or read-only file (antivirus, sync tools) shouldn't take the app down; the change still applies.
        }
    }
}

/// <summary>
/// Windows' own "when I close the lid" setting. Chowder sets it to "Do nothing" while it is in charge, and puts
/// back whatever it was before (Sleep, Hibernate, Shut down or Do nothing) when clamshell mode is off or the app
/// quits. The values it replaced are kept in the settings file per power plan, so a crash or a switch to another
/// plan can't lose them.
/// </summary>
public static class LidAction
{
    private static readonly Guid ButtonsSubgroup = new("4f971e89-eebd-4455-a8de-9e59040e7347");
    private static readonly Guid LidCloseSetting = new("5ca83367-6e45-459f-a27b-476b1d01c936");
    public const uint DoNothing = 0;
    public const uint Sleep = 1;
    public const uint Hibernate = 2;

    /// <param name="keepAwake">True while a "keep awake" timer is running; that overrides the lid on battery too.</param>
    public static void Apply(Settings settings, bool keepAwake = false)
    {
        if (ActiveScheme() is not { } scheme) return;

        // Any other plan Chowder changed (the user switched plans, or Chowder crashed) gets its own values back.
        foreach (var key in settings.OriginalLid.Keys.ToList())
            if (Guid.TryParse(key, out var other) && other != scheme) PutBack(settings, other, active: false);

        var takeOver = Native.HasLid && (settings.Enabled || keepAwake);
        if (!takeOver)
        {
            PutBack(settings, scheme, active: true);
            return;
        }

        if (!settings.OriginalLid.TryGetValue(scheme.ToString(), out var original) || original.Length != 2)
        {
            original = [Read(scheme, ac: true) ?? Sleep, Read(scheme, ac: false) ?? Sleep];
            // Both on "Do nothing" with no record is almost always left over from an older Chowder that didn't
            // quit cleanly (older versions always put back Sleep), not a choice someone made and then installed this.
            if (original[0] == DoNothing && original[1] == DoNothing) original = [Sleep, Sleep];
            settings.OriginalLid[scheme.ToString()] = original;
            settings.Save();
        }

        var changed = Write(scheme, ac: true, DoNothing);
        changed |= Write(scheme, ac: false, settings.AllowOnBattery || keepAwake ? DoNothing : original[1]);
        if (changed) Native.PowerSetActiveScheme(IntPtr.Zero, ref scheme);
    }

    /// <summary>Puts back the user's own lid setting on every plan Chowder changed.</summary>
    public static void Restore(Settings settings)
    {
        var active = ActiveScheme();
        foreach (var key in settings.OriginalLid.Keys.ToList())
            if (Guid.TryParse(key, out var scheme)) PutBack(settings, scheme, active: scheme == active);
    }

    /// <summary>What closing the lid does right now on the current plan and power source.</summary>
    public static uint Current(bool onBattery) =>
        ActiveScheme() is { } scheme ? Read(scheme, ac: !onBattery) ?? Sleep : Sleep;

    private static void PutBack(Settings settings, Guid scheme, bool active)
    {
        if (!settings.OriginalLid.Remove(scheme.ToString(), out var original)) return;
        if (original.Length == 2)
        {
            var changed = Write(scheme, ac: true, original[0]);
            changed |= Write(scheme, ac: false, original[1]);
            if (changed && active) Native.PowerSetActiveScheme(IntPtr.Zero, ref scheme);
        }
        settings.Save();
    }

    private static Guid? ActiveScheme()
    {
        if (Native.PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero) return null;
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { Native.LocalFree(ptr); }
    }

    private static uint? Read(Guid scheme, bool ac)
    {
        var sub = ButtonsSubgroup;
        var setting = LidCloseSetting;
        var result = ac
            ? Native.PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out var value)
            : Native.PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out value);
        return result == 0 ? value : null;
    }

    /// <summary>Writes the value if it differs. Returns true if something changed.</summary>
    private static bool Write(Guid scheme, bool ac, uint value)
    {
        if (Read(scheme, ac) == value) return false;
        var sub = ButtonsSubgroup;
        var setting = LidCloseSetting;
        var result = ac
            ? Native.PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, value)
            : Native.PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, value);
        return result == 0;
    }
}

public static class StartupEntry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Chowder";

    public static void Set(bool enabled)
    {
#if STORE
        StorePackage.SetStartupTask(enabled);
#else
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;
        if (enabled && Environment.ProcessPath is { } exe)
            key.SetValue(ValueName, $"\"{exe}\" --background");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
#endif
    }
}
