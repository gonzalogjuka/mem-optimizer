using System.Runtime.InteropServices;
using Microsoft.Win32;
using static MemOptimizer.Core.Native.NativeMethods;

namespace MemOptimizer.Core.Probes;

/// <summary>Reads the Windows settings that affect games. Never changes them.</summary>
public static class GamingProbe
{
    private static readonly Guid PowerSaverPlan = new("a1841308-3541-4fab-bc81-f71556f20b4a");
    private static readonly Guid ProcessorSettings = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid ProcessorMaximumState = new("bc5038f7-23e0-4960-96da-33abaf5935ec");

    public static GamingInfo Collect()
    {
        var (saver, cpuMax) = PowerPlan();
        const string dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
        return new GamingInfo(
            Displays: Displays(),
            PowerSaver: saver,
            CpuMaxPercent: cpuMax,
            // Both are the Windows defaults when the value does not exist: Game Mode on, recording off.
            GameMode: UserDword(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) != 0,
            BackgroundRecording: UserDword(dvr, "HistoricalCaptureEnabled", 0) != 0 && UserDword(dvr, "AppCaptureEnabled", 1) != 0);
    }

    private static List<DisplayInfo> Displays()
    {
        var displays = new List<DisplayInfo>();
        var device = new DISPLAY_DEVICE { cb = (uint)Marshal.SizeOf<DISPLAY_DEVICE>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref device, 0); i++)
        {
            if ((device.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) == 0)
                continue;
            var mode = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(device.DeviceName, ENUM_CURRENT_SETTINGS, ref mode) || mode.dmDisplayFrequency <= 1)
                continue; // 0 and 1 mean "hardware default": the real rate is unknown
            var (width, height, current) = (mode.dmPelsWidth, mode.dmPelsHeight, mode.dmDisplayFrequency);

            uint max = current;
            for (int n = 0; EnumDisplaySettings(device.DeviceName, n, ref mode); n++)
            {
                if (mode.dmPelsWidth == width && mode.dmPelsHeight == height && (mode.dmDisplayFlags & DM_INTERLACED) == 0)
                    max = Math.Max(max, mode.dmDisplayFrequency);
            }
            // "\\.\DISPLAY1" → "Monitor 1"
            string name = device.DeviceName.Replace(@"\\.\DISPLAY", "Monitor ");
            displays.Add(new DisplayInfo(name, (int)width, (int)height, (int)current, (int)max));
        }
        return displays;
    }

    private static (bool Saver, int? CpuMax) PowerPlan()
    {
        if (PowerGetActiveScheme(0, out nint pointer) != 0)
            return (false, null);
        var plan = Marshal.PtrToStructure<Guid>(pointer);
        LocalFree(pointer);
        uint status = PowerReadACValueIndex(0, plan, ProcessorSettings, ProcessorMaximumState, out uint max);
        return (plan == PowerSaverPlan, status == 0 ? (int)max : null);
    }

    private static int UserDword(string path, string name, int fallback)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name) is int value ? value : fallback;
    }
}
