using Microsoft.Win32;
using System;
using System.Drawing;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Lumio;

public partial class App : Application
{
    private EventWaitHandle? _show;
    private RegisteredWaitHandle? _listener;
    private Forms.NotifyIcon? _tray;
    private Icon? _icon;
    private PanelViewModel? _vm;
    private PanelWindow? _panel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Lite setup probes the actual apphost before installing, without touching the tray or settings.
        if (e.Args is ["--check-runtime"]) { Shutdown(0); return; }
        if (e.Args is ["--self-test", var path]) { SmokeTest.Run(path); return; }
        if (e.Args is ["--simulate", var output]) { SmokeTest.Run(output, readHardware: false); return; }
        if (e.Args is ["--verify-update", var folder]) { SmokeTest.VerifyRelease(folder); return; }
        bool background = Array.Exists(e.Args, s => s == "--background");
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Lumio.Open.987C2520", out bool first);
        if (!first) { if (!background) _show.Set(); Shutdown(); return; }
        _ = Updates.CleanCacheAsync();
        _vm = new PanelViewModel(Preferences.Load());
        MainWindow = _panel = new PanelWindow(_vm);
        new System.Windows.Interop.WindowInteropHelper(_panel).EnsureHandle();
        _listener = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Dispatcher.InvokeAsync(() => _panel.Open(false)), null, -1, false);
        _icon = LoadIcon();
        _tray = new Forms.NotifyIcon { Icon = _icon, Text = "Lumio", Visible = true };
        _vm.PropertyChanged += (_, _) => { var text = _vm.ToolTip; _tray.Text = text[..Math.Min(63,text.Length)]; };
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Right) _panel.Open(true);
            if (args.Button != Forms.MouseButtons.Left) return;
            if (_panel.IsVisible) _panel.Collapse();
            else if (Environment.TickCount64 - _panel.HiddenAt > 220) _panel.Open(false);
        };
        SystemEvents.DisplaySettingsChanged += DisplaysChanged;
        SystemEvents.UserPreferenceChanged += PreferenceChanged;
        SystemEvents.PowerModeChanged += PowerChanged;
        if (!background) _panel.Open(false);
        else _ = _vm.RefreshAsync();
    }
    internal static Icon LoadIcon()
    {
        using var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/Lumio.ico")).Stream;
        return new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }
    private void DisplaysChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() => _vm?.RefreshAsync(true));
    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.InvokeAsync(() => _panel?.ApplyTheme());
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is PowerModes.Suspend or PowerModes.Resume)
            Dispatcher.InvokeAsync(() =>
            {
                _panel?.CancelScreenOff();
                if (e.Mode == PowerModes.Resume) _ = _vm?.RefreshAsync(true);
            });
    }
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (_panel != null) _panel.IsExiting = true;
        base.OnSessionEnding(e);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
        SystemEvents.UserPreferenceChanged -= PreferenceChanged;
        SystemEvents.PowerModeChanged -= PowerChanged;
        _listener?.Unregister(null); _show?.Dispose();
        _tray?.Dispose(); _icon?.Dispose(); _vm?.Dispose();
        base.OnExit(e);
    }
}
