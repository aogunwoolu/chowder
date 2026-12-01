using System.Collections.Generic;
using System.Linq;

namespace Chowder;

/// <summary>Plain-language descriptions of what Chowder is doing right now.</summary>
public static class Status
{
    public static (string Headline, string Detail) Describe(Watcher w, Settings s)
    {
        var names = w.ExternalDisplays.Select(d => d.Name).ToList();

        if (!s.Enabled)
            return ("Paused", "Closing the lid will put the laptop to sleep, as Windows normally does.");

        if (w.Lid == LidState.Closed)
        {
            if (names.Count > 0)
                return ("Running with the lid closed", $"Showing on {JoinNames(names)}.");
            var left = w.SecondsUntilSleep ?? s.GraceSeconds;
            return ($"Sleeping in {left} s", "Connect a display to keep it awake.");
        }

        if (names.Count == 0)
            return ("Lid open", "No external display. Closing the lid now will put the laptop to sleep.");

        var detail = names.Count == 1
            ? $"{names[0]} is connected, so you can close the lid."
            : $"{JoinNames(names)} are connected, so you can close the lid.";
        if (w.OnBattery && !s.AllowOnBattery)
            detail = "You're on battery, so closing the lid will sleep the laptop. Plug in or allow battery use below.";
        return ("Lid open", detail);
    }

    public static string Short(Watcher w, Settings s)
    {
        if (!s.Enabled) return "paused";
        var displays = Watcher.Plural(w.ExternalCount, "display");
        return w.Lid switch
        {
            LidState.Closed when w.ExternalCount == 0 => $"sleeping in {w.SecondsUntilSleep ?? s.GraceSeconds} s",
            LidState.Closed => $"lid closed, {displays}",
            _ => $"lid open, {displays}",
        };
    }

    public static string Power(Watcher w) =>
        w.OnBattery ? $"Battery, {w.BatteryPercent}%" : "Plugged in";

    public static string Lid(Watcher w) => w.Lid switch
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
