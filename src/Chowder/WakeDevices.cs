using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Chowder;

public sealed class WakeDevice
{
    public required string Name { get; init; }
    public bool CanWake { get; set; }
}

/// <summary>
/// Which keyboards and mice are allowed to wake the laptop from sleep, read and changed through powercfg.
/// Reading needs no special rights; changing one asks for administrator permission.
/// </summary>
public static class WakeDevices
{
    private static readonly Regex InputDevice = new("keyboard|mouse|pointing|touchpad|trackpad", RegexOptions.IgnoreCase);

    public static Task<List<WakeDevice>> LoadAsync() => Task.Run(() =>
    {
        var armed = Query("wake_armed").ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Query("wake_programmable")
            .Where(n => InputDevice.IsMatch(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n)
            .Select(n => new WakeDevice { Name = n, CanWake = armed.Contains(n) })
            .ToList();
    });

#if STORE
    // Store apps can't ask for administrator permission, so that build has no way to change a device.
    public static Task<bool> SetAsync(string name, bool canWake) => Task.FromResult(false);
#else
    /// <summary>Returns true if the change was made; false if it was refused or cancelled.</summary>
    public static Task<bool> SetAsync(string name, bool canWake) => Task.Run(() =>
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powercfg.exe",
                $"{(canWake ? "/deviceenablewake" : "/devicedisablewake")} \"{name}\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null) return false;
            p.WaitForExit(15000);
            return p.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return false; // The permission prompt was cancelled, or powercfg didn't finish in time.
        }
    });
#endif

    private static IEnumerable<string> Query(string kind)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powercfg.exe", $"/devicequery {kind}")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
            });
            if (p is null) return Array.Empty<string>();
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(10000);
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                         .Where(l => !l.Equals("NONE", StringComparison.OrdinalIgnoreCase))
                         .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}
