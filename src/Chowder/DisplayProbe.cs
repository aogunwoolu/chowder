using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static Chowder.Native;

namespace Chowder;

public sealed record DisplayInfo(string Name, bool IsInternal);

/// <summary>Lists the displays Windows is currently showing something on.</summary>
public static class DisplayProbe
{
    // Output technologies Windows uses for a laptop's own panel.
    private const uint TechInternal = 0x80000000;
    private const uint TechDisplayPortEmbedded = 11;
    private const uint TechUdiEmbedded = 13;

    /// <summary>The active displays, or null if Windows couldn't say (mid-change); that is not "no displays".</summary>
    public static IReadOnlyList<DisplayInfo>? GetActive()
    {
        // The topology can change between the size query and the real query, so retry a couple of times.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out var pathCount, out var modeCount) != 0)
                return null;

            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            var status = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (status == ERROR_INSUFFICIENT_BUFFER) continue;
            if (status != 0) return null;

            var result = new List<DisplayInfo>();
            var seen = new HashSet<(uint, int, uint)>();
            for (var i = 0; i < pathCount; i++)
            {
                var target = paths[i].targetInfo;
                if (!seen.Add((target.adapterId.LowPart, target.adapterId.HighPart, target.id))) continue;

                var isInternal = target.outputTechnology is TechInternal or TechDisplayPortEmbedded or TechUdiEmbedded;
                result.Add(new DisplayInfo(isInternal ? "Built-in screen" : FriendlyName(target), isInternal));
            }
            return result;
        }
        return null;
    }

    private static string FriendlyName(DISPLAYCONFIG_PATH_TARGET_INFO target)
    {
        var request = new DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
            {
                type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                adapterId = target.adapterId,
                id = target.id,
            },
        };

        if (DisplayConfigGetDeviceInfo(ref request) == 0 && !string.IsNullOrWhiteSpace(request.monitorFriendlyDeviceName))
            return request.monitorFriendlyDeviceName.Trim();
        return "External display";
    }
}
