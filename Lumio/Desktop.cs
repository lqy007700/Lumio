using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace Lumio;

internal static class Desktop
{
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetStyle(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetStyle(IntPtr handle, int index, int value);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(System.Drawing.Point pt, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool PostMessage(IntPtr window, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] private static extern IntPtr RegisterPowerSettingNotification(IntPtr window, in Guid setting, uint flags);
    [DllImport("user32.dll")] internal static extern bool UnregisterPowerSettingNotification(IntPtr notification);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Time; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerSetting { public Guid Setting; public uint Length, State; }

    private static readonly Guid SessionDisplayStatus = new("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");
    internal static uint? LastInputTime()
    {
        var info = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref info) ? info.Time : null;
    }

    internal static (IntPtr Registration, HwndSourceHook Hook) ObserveDisplayPower(IntPtr window, Action<bool> onChanged)
    {
        HwndSourceHook hook = Receive;
        HwndSource.FromHwnd(window)!.AddHook(hook);
        var registration = RegisterPowerSettingNotification(window, SessionDisplayStatus, 0);
        // WPF stores hooks weakly. Keep the delegate alive for the panel lifetime.
        return (registration, hook);

        IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WmPowerBroadcast = 0x218, PowerSettingChange = 0x8013;
            if (message == WmPowerBroadcast && wParam == PowerSettingChange && lParam != 0)
            {
                var data = Marshal.PtrToStructure<PowerSetting>(lParam);
                if (data.Setting == SessionDisplayStatus && data.Length == sizeof(uint) && data.State <= 1)
                    onChanged(data.State == 1);
            }
            return 0;
        }
    }

    // ES_CONTINUOUS is thread-local. Both transitions must run on the dispatcher.
    internal static bool StayAwake(bool value) => SetThreadExecutionState(value ? 0x80000003u : 0x80000000u) != 0;
    internal static bool PowerOff(Window panel, bool broadcast)
    {
        IntPtr target = broadcast ? new IntPtr(0xffff) : new WindowInteropHelper(panel).Handle;
        return target != 0 && PostMessage(target, 0x112, 0xF170, 2);
    }

    internal static void PlacePanel(Window window, Screen screen)
    {
        var area = screen.WorkingArea;
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var monitor = MonitorFromPoint(area.Location, 2);
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        var width = (int)Math.Round(window.Width * scale);
        var height = (int)Math.Round(window.Height * scale);
        SetWindowPos(handle, -1, area.Right - width, area.Bottom - height, width, height, 0x10);
    }

    internal static void MakeToolWindow(IntPtr handle, bool clickThrough)
    {
        const int ExtendedStyle = -20, ToolWindow = 0x80, Transparent = 0x20, NoActivate = 0x8000000;
        SetStyle(handle, ExtendedStyle, GetStyle(handle, ExtendedStyle) | ToolWindow | (clickThrough ? Transparent | NoActivate : 0));
    }

    internal static void Cover(Window overlay, Screen screen)
    {
        var r = screen.Bounds;
        SetWindowPos(new WindowInteropHelper(overlay).Handle, -1, r.Left, r.Top, r.Width, r.Height, 0x10);
    }
}

// A single pointer-transparent layer per screen, combining amber warmth and software dimming.
internal sealed class FilterWindow : Window
{
    internal FilterWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false;
        Topmost = true;
        Width = Height = 1;
        SourceInitialized += (_, _) => Desktop.MakeToolWindow(new WindowInteropHelper(this).Handle, true);
    }

    internal void Apply(Screen screen, double dim, double warmth)
    {
        var alpha = 1 - (1 - dim) * (1 - warmth);
        if (alpha < .001) { Hide(); return; }
        var tint = warmth * (1 - dim) / alpha;
        Background = new SolidColorBrush(Color.FromArgb((byte)(255 * alpha), (byte)(255 * tint), (byte)(155 * tint), (byte)(44 * tint)));
        if (!IsVisible) { Show(); Desktop.Cover(this, screen); }
    }
}
