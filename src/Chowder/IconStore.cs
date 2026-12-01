using System.Collections.Generic;
using System.Drawing;
using Microsoft.Win32;

namespace Chowder;

/// <summary>Loads the tray icons, picking the variant that is readable on the current taskbar colour.</summary>
public static class IconStore
{
    private static readonly Dictionary<string, Icon> Cache = new();

    public static Icon Tray(bool enabled)
    {
        var glyph = TaskbarIsLight() ? "black" : "white";
        var state = enabled ? "on" : "off";
        return Load($"tray-{glyph}-{state}.ico");
    }

    private static Icon Load(string file)
    {
        if (Cache.TryGetValue(file, out var cached)) return cached;
        using var stream = typeof(IconStore).Assembly.GetManifestResourceStream($"Chowder.Assets.{file}")!;
        var icon = new Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
        Cache[file] = icon;
        return icon;
    }

    private static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
    }
}
