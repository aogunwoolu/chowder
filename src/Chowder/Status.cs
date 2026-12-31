using System;
using System.Collections.Generic;
using System.Linq;

namespace Chowder;

/// <summary>Plain-language descriptions of what Chowder is doing right now.</summary>
public static class Status
{
    public static (string Headline, string Detail) Describe(Watcher w, Settings s)
    {
        var names = w.ExternalDisplays.Select(d => d.Name).ToList();

        if (w.KeepAwakeActive)
            return (KeepAwakeText(w), "Even with the lid closed and nothing connected.");

        if (!Native.HasLid)
            return ("This PC has no lid", "Clamshell mode is for laptops, so it stays off here. Keep awake still works.");

        if (w.HandedBack)
            return ($"{(w.HandBackHibernates ? "Hibernating" : "Sleeping")} in {w.SecondsUntilSleep ?? s.GraceSeconds} s",
                !s.Enabled ? "Clamshell mode is off, so the closed lid does what Windows is set to do. Turn it back on to stay awake."
                : w.OnBattery && !s.AllowOnBattery ? "You're on battery and battery use is off. Plug in to stay awake."
                : "The lid is closed and Windows is set to act on it.");

        if (!s.Enabled)
            return ("Clamshell mode is off", "Closing the lid does what Windows is set to do, usually sleep. Turn clamshell mode on to keep working on your monitor.");

        if (w.Lid == LidState.Closed)
        {
            if (names.Count > 0)
            {
                var detail = $"Showing on {JoinNames(names)}.";
                if (w.OnBattery && w.BatteryPercent >= 0)
                    detail += $" On battery, {w.BatteryPercent}% left.";
                return ("Running with the lid closed", detail);
            }
            var left = w.SecondsUntilSleep ?? s.GraceSeconds;
            return ($"Sleeping in {left} s", "Connect a display to keep it awake.");
        }

        if (names.Count == 0)
            return ("Lid open", "No external display. Closing the lid now will put the laptop to sleep.");

        var openDetail = names.Count == 1
            ? $"{names[0]} is connected, so you can close the lid."
            : $"{JoinNames(names)} are connected, so you can close the lid.";
        if (w.OnBattery && !s.AllowOnBattery)
            openDetail = "You're on battery, so closing the lid will sleep the laptop. Plug in or allow battery use in Settings.";
        return ("Lid open", openDetail);
    }

    public static string Short(Watcher w, Settings s)
    {
        if (w.KeepAwakeActive) return KeepAwakeText(w).ToLowerInvariant();
        if (w.HandedBack) return $"{(w.HandBackHibernates ? "hibernating" : "sleeping")} in {w.SecondsUntilSleep ?? s.GraceSeconds} s";
        if (!Native.HasLid) return "no lid on this PC";
        if (!s.Enabled) return "paused";
        var displays = Watcher.Plural(w.ExternalCount, "display");
        return w.Lid switch
        {
            LidState.Closed when w.ExternalCount == 0 => $"sleeping in {w.SecondsUntilSleep ?? s.GraceSeconds} s",
            LidState.Closed => $"lid closed, {displays}",
            _ => $"lid open, {displays}",
        };
    }

    /// <summary>What the laptop drawing shows: "Lid closed, 2 displays". Never repeats the headline's timer.</summary>
    public static string Drawing(Watcher w)
    {
        if (!Native.HasLid) return "No lid on this PC";
        var displays = w.ExternalCount == 0 ? "no displays" : Watcher.Plural(w.ExternalCount, "display");
        return w.Lid switch
        {
            LidState.Closed => $"Lid closed, {displays}",
            LidState.Open => $"Lid open, {displays}",
            _ => "Checking the lid",
        };
    }

    /// <summary>"Awake until 17:40" or "Awake until you stop it".</summary>
    public static string KeepAwakeText(Watcher w) =>
        w.KeepAwakeUntil is { } until && until != DateTime.MaxValue
            ? $"Awake until {until.ToLocalTime():HH:mm}"
            : w.KeepAwakePluggedIn ? "Awake while plugged in" : "Awake until you stop it";

    public static string Power(Watcher w)
    {
        var pct = w.BatteryPercent;
        if (w.OnBattery) return pct >= 0 ? $"Battery, {pct}%" : "Battery";
        return pct >= 0 && pct < 100 ? $"Plugged in, {pct}%" : "Plugged in";
    }

    public static string Lid(Watcher w) => !Native.HasLid ? "None" : w.Lid switch
    {
        LidState.Closed => "Closed",
        LidState.Open => "Open",
        _ => "Checking",
    };

    public static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
}
