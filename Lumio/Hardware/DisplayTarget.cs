#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Lumio.Hardware;

internal sealed class DisplayTarget
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    internal string Id { get; }
    internal string ScreenName { get; }
    internal string Name { get; }
    internal IntPtr Monitor { get; }
    internal bool IsInternal { get; }

    private DisplayTarget(string id, string screenName, IntPtr monitor, TargetName target)
    {
        Id = id;
        ScreenName = screenName;
        Monitor = monitor;
        // LVDS, embedded DisplayPort, embedded UDI, INTERNAL.
        IsInternal = target.Technology is 6 or 11 or 13 or 0x80000000;
        Name = string.IsNullOrWhiteSpace(target.FriendlyName)
            ? (IsInternal ? "内置显示屏" : "外接显示器")
            : target.FriendlyName.Trim();
    }

    internal bool IsCurrent() => Enumerate().Any(t => t.Monitor == Monitor &&
        Names.Equals(t.ScreenName, ScreenName) && Names.Equals(t.Id, Id) && t.IsInternal == IsInternal);

    internal static IReadOnlyList<DisplayTarget> Enumerate()
    {
        var monitors = new Dictionary<string, IntPtr>(Names);
        if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfoW(monitor, ref info) && !string.IsNullOrEmpty(info.Device))
                monitors[info.Device] = monitors.ContainsKey(info.Device) ? IntPtr.Zero : monitor;
            return true;
        }, IntPtr.Zero))
            return Array.Empty<DisplayTarget>();

        var targets = new List<DisplayTarget>();
        var seen = new HashSet<string>(Names);
        var ambiguous = new HashSet<string>(Names);
        foreach (var path in ActivePaths())
        {
            var source = new SourceName { Header = Header.For<SourceName>(1, path.Source) };
            if (DisplayConfigGetDeviceInfo(ref source) != 0 || string.IsNullOrEmpty(source.Device))
                continue;

            // Count every active path, even when one target in a clone group cannot be read.
            if (!seen.Add(source.Device))
                ambiguous.Add(source.Device);
            if (path.Available == 0 || !monitors.TryGetValue(source.Device, out var monitor) || monitor == IntPtr.Zero)
                continue;

            var target = new TargetName { Header = Header.For<TargetName>(2, path.Target) };
            if (DisplayConfigGetDeviceInfo(ref target) != 0 || string.IsNullOrWhiteSpace(target.DevicePath))
                continue;

            targets.Add(new DisplayTarget(target.DevicePath, source.Device, monitor, target));
        }

        // Never disambiguate identical models by primary screen or enumeration order.
        return targets.Where(t => !ambiguous.Contains(t.ScreenName))
            .GroupBy(t => t.Id, Names).Where(group => group.Count() == 1)
            .Select(group => group.Single()).ToArray();
    }

    private static IEnumerable<DisplayPath> ActivePaths()
    {
        const uint OnlyActivePaths = 2;
        const int InsufficientBuffer = 122;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(OnlyActivePaths, out uint count, out uint modes) != 0 || count == 0)
                break;
            var paths = new DisplayPath[count];
            int error = QueryDisplayConfig(OnlyActivePaths, ref count, paths, ref modes, new ModeInfo[modes], IntPtr.Zero);
            if (error == 0)
                return paths.Take((int)count);
            if (error != InsufficientBuffer)
                break;
        }
        return Array.Empty<DisplayPath>();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public uint Size;
        public int Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Endpoint
    {
        public uint AdapterLow, AdapterHigh, Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayPath
    {
        public Endpoint Source;
        public uint SourceMode, SourceFlags;
        public Endpoint Target;
        public uint TargetMode, Technology, Rotation, Scaling, RefreshNumerator, RefreshDenominator;
        public uint ScanLineOrdering, Available, TargetFlags, Flags;
    }

    // QueryDisplayConfig requires storage for DISPLAYCONFIG_MODE_INFO even when only paths are read.
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct ModeInfo { }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Type, Size;
        public Endpoint Endpoint;

        public static Header For<T>(uint type, Endpoint endpoint) where T : struct =>
            new() { Type = type, Size = (uint)Marshal.SizeOf<T>(), Endpoint = endpoint };
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        public Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TargetName
    {
        public Header Header;
        public uint Flags, Technology;
        public ushort Manufacturer, Product;
        public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
    }

    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rectangle, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
        ref uint modeCount, [Out] ModeInfo[] modes, IntPtr topology);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref SourceName source);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref TargetName target);
}
