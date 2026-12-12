#nullable enable

using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lumio.Hardware;

internal static class DdcBrightness
{
    private const byte Luminance = 0x10;
    private const uint SetParameter = 1;
    private const uint BrightnessCapability = 0x00000002;

    internal static BrightnessDevice? Open(DisplayTarget target)
    {
        // A physical handle has no PnP ID. Only a one-to-one HMONITOR is safe to use.
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(target.Monitor, out uint count) || count != 1 ||
            !GetPhysicalMonitorsFromHMONITOR(target.Monitor, 1, out var physical))
            return null;

        var handle = new PhysicalHandle(physical.Handle);
        bool retained = false;
        try
        {
            if (handle.IsInvalid)
                return null;

            // Probe only the continuous luminance feature. Windows may reject the monitor's
            // MCCS version when parsing its full capabilities, even if this feature works.
            uint min = 0;
            bool useVcp = GetVCPFeatureAndVCPFeatureReply(handle, Luminance, out uint type,
                out uint current, out uint max);
            if (useVcp)
            {
                if (type != SetParameter || max > ushort.MaxValue)
                    return null;
            }
            else if (!GetMonitorCapabilities(handle, out uint capabilities, out _) ||
                     (capabilities & BrightnessCapability) == 0 ||
                     !GetMonitorBrightness(handle, out min, out current, out max))
            {
                return null;
            }

            if (max <= min || current < min || current > max || !target.IsCurrent())
                return null;

            long range = max - min;
            int Percent(uint raw) => (int)(((raw - min) * 100L + range / 2) / range);
            int? Set(int value)
            {
                uint raw = min + (uint)((value * range + 50) / 100);
                bool success = useVcp ? SetVCPFeature(handle, Luminance, raw) : SetMonitorBrightness(handle, raw);
                return success ? Percent(raw) : null;
            }

            var device = new BrightnessDevice(target, Percent(current), Set, handle);
            retained = true;
            return device;
        }
        finally
        {
            if (!retained)
                handle.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }

    // DXVA2 can issue handle 0 for the first monitor, including on successful VCP reads.
    private sealed class PhysicalHandle : SafeHandleMinusOneIsInvalid
    {
        internal PhysicalHandle(IntPtr value) : base(true) => SetHandle(value);
        protected override bool ReleaseHandle() => DestroyPhysicalMonitor(handle);
    }

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, out PhysicalMonitor physical);

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool DestroyPhysicalMonitor(IntPtr handle);

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(PhysicalHandle handle, byte code,
        out uint type, out uint current, out uint max);

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool SetVCPFeature(PhysicalHandle handle, byte code, uint value);

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool GetMonitorCapabilities(PhysicalHandle handle, out uint capabilities, out uint temperatures);

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool GetMonitorBrightness(PhysicalHandle handle, out uint min, out uint current, out uint max);

    [DllImport("dxva2.dll", ExactSpelling = true)]
    private static extern bool SetMonitorBrightness(PhysicalHandle handle, uint value);
}
