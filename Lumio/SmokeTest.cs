using Lumio.Hardware;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Lumio;

// This diagnostic only reads real monitors. The panel runs against a simulated display.
internal static class SmokeTest
{
    private sealed class RefreshSnapshot(PanelViewModel vm)
    {
        public bool HasDisplay => true;
        public bool Ready => false;
        public string DisplayName => vm.DisplayName;
        public string WarmLabel => vm.WarmLabel;
        public string TimeLabel => vm.TimeLabel;
        public int Brightness { get; set; } = vm.Brightness;
        public bool Eye { get; set; } = vm.Eye;
        public bool Awake { get; set; } = vm.Awake;
    }
    internal static async void VerifyRelease(string folder)
    {
        try
        {
            var manifest = File.ReadAllText(Path.Combine(folder, "update.json"));
            var package = Updates.Parse(manifest, new Version(0, 0, 0), Updates.Edition);
            if (package == null || package.Version != Updates.Current || Updates.Parse(manifest, Updates.Current, Updates.Edition) != null)
                throw new InvalidDataException();
            using var stream = File.OpenRead(Path.Combine(folder, Path.GetFileName(package.Url)));
            await Updates.VerifyInstallerAsync(stream, package, default);
            Application.Current.Shutdown(0);
        }
        catch (Exception) { Application.Current.Shutdown(1); }
    }

    public static async void Run(string directory, bool readHardware = true)
    {
        Directory.CreateDirectory(directory);
        var log = Path.Combine(directory, "test.log");
        File.WriteAllText(log, "Lumio smoke test\n");
        void Check(bool passed, string name)
        {
            if (!passed) throw new InvalidOperationException(name);
            File.AppendAllText(log, $"PASS  {name}\n");
        }
        try
        {
            await CheckUpdates(Check);
            var json = Path.Combine(directory, "test.json");
            File.WriteAllText(json, "{invalid");
            Check(Preferences.Load(json).Delay == 3, "corrupt JSON fallback");
            var prefs = new Preferences { Theme = 0, Warmth = 140, Minutes = 123 };
            Check(prefs.Save(json) && Preferences.Load(json) is { Warmth: 100, Minutes: 30 }, "JSON round trip and range validation");
            File.WriteAllText(json, """{"Warmth":38,"LastDisplay":"legacy"}""");
            Check(Preferences.Load(json) is { Warmth:38, LastDisplay:"legacy", Scenes.Length:4 }, "legacy settings load with four presets");
            File.WriteAllText(json, """{"Scenes":[null,{"Name":"测试","Brightness":120,"Warmth":-1,"Icon":77,"Minutes":-2}]}""");
            var validated = Preferences.Load(json).Scenes;
            Check(validated.Length == 4 && validated[0].Name == "办公" && validated[1] is { Brightness:100, Warmth:0, Icon:1, Minutes:30 }, "invalid preset repaired per slot");
            using var icon = App.LoadIcon();
            using var tray = new Forms.NotifyIcon { Icon = icon, Text = "Lumio 测试", Visible = true };
            Check(icon.Handle != 0 && tray.Visible, "tray icon loaded and registered");
            tray.Visible = false;
            // Alpha below 1/255 rounds to zero. Verify the actual overlay HWND without tinting the desktop.
            var filter = new FilterWindow();
            filter.Apply(Forms.Screen.AllScreens[0], .0011, 0);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(filter.IsVisible && !filter.IsActive && !filter.IsHitTestVisible &&
                filter.Background is SolidColorBrush { Color.A: 0 } && filter.ActualWidth > 1, "transparent filter window");
            filter.Close();
            using var service = new BrightnessService();

            var found = readHardware ? await Task.Run(service.Discover) : Array.Empty<BrightnessDevice>();
            foreach (var d in found) File.AppendAllText(log, $"READ  {d.Name}  {d.Value}%\n");
            Check(Forms.Screen.AllScreens.Length > 0, "screen enumeration");
            using var vm = new PanelViewModel(new Preferences { Theme = 0, Eye = true }, true);
            var screen = new Display(Forms.Screen.AllScreens[0], null, 1) { Level = 72 };
            vm.Displays.Add(screen); vm.Select(screen);
            var panel = new PanelWindow(vm, true) { Left = -30000, Top = -30000, ShowActivated = false };
            panel.ShowPanel(true);
            Check(panel.Surface.Opacity == 1 && panel.Surface.RenderTransform is TranslateTransform, "opening starts fully opaque with slide prepared");
            panel.Collapse();
            panel.ShowPanel(false);
            Check(panel.Surface.Opacity == 1 && !panel.Surface.RenderTransform.HasAnimatedProperties, "rapid reopen respects disabled animation");
            panel.Collapse();
            panel.ShowPanel(true);
            await Task.Delay(220);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(panel.Surface.Opacity == 1 && panel.Surface.RenderTransform.Value.OffsetY == 0, "slide finishes without a fade");
            panel.Home.DataContext = new RefreshSnapshot(vm);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!panel.SceneStrip.Children[0].IsEnabled && panel.SceneStrip.Children[0].Opacity == 1, "cached scene buttons stay opaque while input is locked");
            var less = (Button)((Grid)panel.BrightnessBar.Parent).Children[0];
            Check(!panel.ScreenButton.IsEnabled && panel.ScreenButton.Opacity == 1 && !less.IsEnabled && less.Opacity == 1,
                "display and brightness buttons stay opaque during discovery");
            panel.Home.ClearValue(FrameworkElement.DataContextProperty);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(panel.ScreenButton.IsEnabled && less.IsEnabled && panel.SceneStrip.IsEnabled, "controls unlock after discovery");
            void Capture(string name)
            {
                panel.UpdateLayout();
                var image = new RenderTargetBitmap((int)panel.Width * 2, (int)panel.Height * 2,192,192,PixelFormats.Pbgra32);
                image.Render(panel);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
                using var file = File.Create(Path.Combine(directory, name + ".png")); png.Save(file);
            }
            static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(panel.BrightnessBar.Value == 72, "initial slider binding");
            Capture("day");
            if (found.Count > 0)
            {
                var real = new Display(Forms.Screen.AllScreens[0], found[0], 1);
                vm.Displays.Add(real); vm.Select(real);
                Check(vm.Brightness == found[0].Value && vm.DisplayName == found[0].Name, "hardware binding (read only)");
                Capture("device");
                vm.Select(screen); vm.Displays.Remove(real);
            }
            panel.BrightnessBar.Value = 10;
            Check(vm.Brightness == 10, "slider input updates display");
            vm.Brightness = -5; Check(vm.Brightness == 0, "lower bound");
            vm.Brightness = 125; Check(vm.Brightness == 100, "upper bound");
            vm.Brightness = 10; vm.Prefs.Theme = 1; panel.ApplyTheme();
            vm.SetMinutes(15); vm.Awake = true;
            await Task.Delay(160);
            Capture("night");
            vm.Tick(Environment.TickCount64 + 901000);
            Check(!vm.Awake, "timed keep-awake expires");
            vm.SetMinutes(0); vm.Awake = true; vm.Tick(long.MaxValue);
            Check(vm.Awake, "indefinite keep-awake"); vm.Awake = false;
            Click(panel.Gear); Capture("settings");
            Check(panel.UseBroadcast.IsChecked == false, "standard off is the default");
            panel.UseBroadcast.IsChecked = true;
            panel.UseBroadcast.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(vm.Prefs.Save(json) && Preferences.Load(json).BroadcastOff, "compatibility mode persists");
            panel.UseBroadcast.IsChecked = false;
            panel.UseBroadcast.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(!vm.Prefs.BroadcastOff, "return to standard off");
            Check(panel.Settings.IsVisible, "open settings");
            Click(panel.CheckUpdate);
            Check(panel.UpdatePanel.IsVisible && panel.UpdateTitle.Text == "已是最新版本", "manual update check with no network in simulation");
            panel.ShowAvailableUpdate(new UpdatePackage(new Version(1, 2, 3), "", 6210000, ""));
            Capture("update");
            Check(panel.UpdateAction.Content is "更新并重启" && panel.UpdateTitle.Text.Contains("1.2.3"), "update requires explicit confirmation");
            Click(panel.CloseDialog); Click(panel.Gear);
            Click((Button)panel.Themes.Children[0]); Check(vm.Prefs.Theme == 0, "theme switch");
            Click(panel.CloseDialog);
            Click(panel.ScreenButton); Check(panel.Choices.Children.Count == 1, "display picker"); Click(panel.CloseDialog);
            Click(panel.DurationButton); Click((Button)panel.Choices.Children[1]); Check(vm.Prefs.Minutes == 30, "duration picker");
            Click(panel.WarmButton); vm.Eye = false; panel.WarmthBar.Value = 63;
            Check(vm.Eye && vm.Warmth == 63, "warmth binding"); Capture("warmth"); Click(panel.CloseDialog);
            Button Preset(int i) => (Button)panel.SceneStrip.Children[i];
            Check(panel.SceneStrip.Children.Count == 4 && vm.ActiveScene == null, "no preset auto-applied on launch");
            Click(Preset(0)); await Task.Delay(360);
            Check(vm is { ActiveScene:0, Brightness:54, Eye:true, Warmth:20, Awake:false, SceneModified:false } && panel.BrightnessBar.Value == 54, "office preset and slider");
            Capture("office");
            Click(Preset(1)); await Task.Delay(350);
            Check(vm is { ActiveScene:1, Brightness:72, Eye:false, Awake:true } && vm.Prefs.Minutes == 30, "game preset enables timed keep-awake");
            Capture("game");
            Click(Preset(3)); await Task.Delay(65); Click(Preset(2)); await Task.Delay(360);
            Check(vm is { ActiveScene:2, Brightness:44, Eye:false, Awake:true }, "latest scene wins during transition");
            vm.Tick(long.MaxValue); Check(!vm.Awake && vm.SceneModified, "scene keep-awake can expire");
            Check(Preset(2).ToolTip is string hint && hint.Contains("已微调"), "active tooltip reflects deviation");
            vm.ApplyScene(3, true); await Task.Delay(55); panel.BrightnessBar.Value = 29; await Task.Delay(320);
            Check(vm.Brightness == 29 && vm.SceneModified && vm.Prefs.Scenes[3].Brightness == 10 && panel.ModifiedDot.IsVisible, "manual input interrupts fade without editing preset");
            Check(Preset(2).ToolTip is string previous && !previous.Contains("已微调"), "previous scene tooltip resets");
            Capture("adjusted");
            vm.Prefs.Theme = 1; panel.ApplyTheme(); Click(Preset(3)); await Task.Delay(350);
            Check(vm is { Brightness:10, Eye:true, Warmth:60, Awake:false, SceneModified:false }, "reapply restores night preset");
            Capture("scene-night");
            void Edit(int i) => Preset(i).RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                Environment.TickCount, System.Windows.Input.MouseButton.Right) { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
            Edit(3); await Task.Delay(180); Capture("scene-editor-dark");
            Check(panel.SceneEditor.IsVisible && panel.SceneLevel.Value == 10, "right click opens editor");
            panel.SceneLevel.Value = 85; Click(panel.CloseDialog);
            Check(vm.Brightness == 10 && vm.Prefs.Scenes[3].Brightness == 10, "cancel discards draft");
            vm.Prefs.Theme = 0; panel.ApplyTheme(); Edit(1); await Task.Delay(160); Capture("scene-editor");
            panel.SceneName.Text = " "; Click(panel.SaveScene); Check(panel.SceneEditor.IsVisible, "reject blank name");
            panel.SceneName.Text = "自定义一"; panel.SceneLevel.Value = 42; panel.SceneEye.IsChecked = true; panel.SceneWarmth.Value = 31;
            Click((Button)panel.IconChoices.Children[2]); Click((Button)panel.SceneTimes.Children[3]); Click(panel.SaveScene);
            Check(vm.Brightness == 10 && vm.Prefs.Save(json) && Preferences.Load(json).Scenes[1] == new Scene("自定义一", 2, 42, true, 31, true, 120), "save editor values and reload without applying");
            Click(panel.Gear); Click(panel.ManageScenes); Capture("scene-manager");
            Click((Button)((DockPanel)panel.SceneList.Children[3]).Children[1]);
            Check(vm.ActiveScene == 2 && vm.Prefs.Scenes[2].Name == "夜间", "reorder keeps active scene");
            Click(panel.CloseDialog); Click(Preset(1)); await Task.Delay(350);
            Check(vm is { Brightness:42, Eye:true, Warmth:31, Awake:true } && vm.Prefs.Minutes == 120, "edited preset applies");
            Capture("custom");
            var second = new Display(screen.Screen, null, 2) { Level = 88 };
            vm.Displays.Add(second);
            vm.ApplyScene(0, true); vm.Select(second);
            Check(vm.ActiveScene == null && vm.Brightness == 88 && screen.Level == 54, "switching displays completes original fade without touching next display");
            vm.ApplyScene(3, false); vm.Select(screen);
            Check(vm.ActiveScene == 0 && vm.SceneModified && screen.Level == 54 && second.Level == 44, "per-display selection with global warmth and awake");
            vm.Displays.Remove(second);
            vm.Awake = true;
            Click(panel.PowerButton); Capture("countdown"); Click(panel.Cancel);
            Check(!panel.Overlay.IsVisible && panel.IsVisible && vm.Awake, "cancel screen off preserves keep-awake");
            Click(panel.PowerButton);
            for (int i = 0; i < 50 && panel.IsVisible; i++) await Task.Delay(100);
            Check(!panel.IsVisible && !vm.Awake, "simulated screen-off countdown ends keep-awake");
            await vm.RefreshAsync(true);
            await vm.RefreshAsync(true);
            Check(vm.RefreshPending, "display changes deferred while screen is off");
            panel.CancelScreenOff();
            Check(!vm.RefreshPending, "deferred refresh released on wake");
            panel.Show();
            screen.Writing = true;
            Click(panel.PowerButton);
            Click(panel.PowerOffNow);
            Check(panel.IsVisible && panel.Countdown.IsVisible, "immediate off waits for pending brightness write");
            Click(panel.Cancel);
            screen.Writing = false;
            await Task.Delay(350);
            Check(panel.IsVisible && !panel.Countdown.IsVisible, "cancel during brightness write prevents delayed off");
            screen.Writing = true;
            Click(panel.PowerButton); Click(panel.PowerOffNow);
            screen.Writing = false;
            await Task.Delay(350);
            Check(!panel.IsVisible, "immediate off completes after brightness write");
            panel.IsExiting = true; panel.Close();
            await CheckScreenOff(Check);
            File.AppendAllText(log,"OK\n");
            Application.Current.Shutdown(0);
        }
        catch (Exception ex) { File.AppendAllText(log, ex.ToString()); Application.Current.Shutdown(1); }
    }

    private static async Task CheckUpdates(Action<bool, string> check)
    {
        byte[] data = [5, 12, 33];
        string hash = Convert.ToHexStringLower(SHA256.HashData(data));
        var asset = new { size = data.Length, sha256 = hash };
        string json = System.Text.Json.JsonSerializer.Serialize(new System.Collections.Generic.Dictionary<string, object>
        {
            ["version"] = "1.10.0", ["Lumio-Setup-x64.exe"] = asset, ["Lumio-Lite-Setup-x64.exe"] = asset
        });
        var old = new Version(1, 9, 9);
        var lite = Updates.Parse(json, old, "Lite")!;
        check(lite.Url == "https://github.com/lqy007700/Lumio/releases/download/v1.10.0/Lumio-Lite-Setup-x64.exe" &&
            Updates.Parse(json, old, "Full")!.Url.EndsWith("/Lumio-Setup-x64.exe"), "numeric version comparison and edition selection");
        check(Updates.Parse(json, lite.Version, "Lite") == null && Updates.Parse(json, new(2,0,0), "Lite") == null, "no reinstall or downgrade");
        foreach (var bad in new[] { json.Replace(hash, "bad"), json.Replace("1.10.0", "1.10.0-beta"), json.Replace("-Lite-", "-Other-") })
        {
            try { Updates.Parse(bad, old, "Lite"); throw new InvalidOperationException("invalid update accepted"); }
            catch (InvalidDataException) { }
        }
        check(true, "reject missing, preview or invalid assets");
        var progress = new Progress<int>();
        using var copied = new MemoryStream();
        await Updates.CopyAsync(new MemoryStream(data), copied, lite.Size, progress, default);
        copied.Position = 0;
        await Updates.VerifyAsync(copied, lite, default);
        check(copied.Length == data.Length, "valid SHA-256");
        try { await Updates.VerifyAsync(new MemoryStream([5, 12, 34]), lite, default); throw new InvalidOperationException("hash mismatch accepted"); }
        catch (InvalidDataException) { check(true, "reject corrupted update"); }
        foreach (int size in new[] { 2, 4 })
        {
            try { await Updates.CopyAsync(new MemoryStream(data), Stream.Null, size, progress, default); throw new InvalidOperationException("bad size accepted"); }
            catch (InvalidDataException) { }
        }
        check(true, "reject truncated or oversized download");
        try { await Updates.CopyAsync(new MemoryStream(data), Stream.Null, 3, progress, new CancellationToken(true)); throw new InvalidOperationException("ignored cancellation"); }
        catch (OperationCanceledException) { check(true, "cancel update before running installer"); }
        var start = Updates.Setup(@"C:\Temp\update.exe", @"D:\应用 目录", false);
        check(start.ArgumentList.Contains("/LUMIOUPDATE=portable") && start.ArgumentList.Contains(@"/DIR=D:\应用 目录") &&
            Updates.Setup(@"C:\Temp\update.exe", @"C:\Lumio", true).ArgumentList.Contains("/LUMIOUPDATE=installed"), "portable and installed in-place upgrade flags");
#if BUNDLED
        check(Updates.CanUpdate, $"updater enabled for {Updates.Edition}");
#endif
    }

    private static async Task CheckScreenOff(Action<bool, string> check)
    {
        int sent = 0;
        bool paused = false;
        uint? input = 100;
        var guard = new ScreenOffGuard(broadcast => { sent++; return !broadcast; }, () => input, value => paused = value);
        bool missingPaused = false;
        int lateCount = 0;
        var missing = new ScreenOffGuard(broadcast => true, () => 100, value => missingPaused = value);
        var late = new ScreenOffGuard(broadcast => { lateCount++; return true; }, () => 100, _ => { });
        await missing.Request();
        await late.Request();
        await late.DisplayChanged(false);
        var timeout = Task.Delay(5300);

        await guard.Request();
        await guard.DisplayChanged(true);
        check(sent == 1 && paused, "ignore initial on notification without confirmed off");
        await guard.DisplayChanged(false);
        await Task.Delay(2500);
        check(sent == 1 && paused, "no polling or retry while display is off");
        await guard.DisplayChanged(true);
        check(sent == 2 && paused, "unexpected wake after 2.5 seconds retries once");
        await guard.DisplayChanged(false);
        await guard.DisplayChanged(true);
        check(sent == 2 && !paused, "repeated wakes do not loop");
        await guard.Request();
        await guard.DisplayChanged(false);
        var waking = guard.DisplayChanged(true);
        input = 101;
        await waking;
        check(sent == 3 && !paused, "new input during wake cancels retry");
        await guard.Request();
        await guard.DisplayChanged(false);
        waking = guard.DisplayChanged(true);
        guard.Cancel();
        await waking;
        check(sent == 4 && !paused, "reopening panel or resuming cancels retry");
        input = null;
        await guard.Request();
        await guard.DisplayChanged(false);
        await guard.DisplayChanged(true);
        check(sent == 5 && !paused, "unknown input state never retries");
        var failed = new ScreenOffGuard(broadcast => false, () => 100, value => paused = value);
        check(!await failed.Request() && !paused, "failed request releases refresh suppression");
        await timeout;
        await late.DisplayChanged(true);
        check(lateCount == 1 && !missingPaused, "late wake and missing confirmation never retry");

        int broadcasts = 0;
        input = 42;
        var compat = new ScreenOffGuard(broadcast => { broadcasts++; return broadcast; }, () => input, value => paused = value);
        var request = compat.Request(true);
        check(paused && broadcasts == 0, "broadcast waits after panel hides");
        check(await request && broadcasts == 1, "delayed broadcast sent once");
        await compat.DisplayChanged(false);
        await compat.DisplayChanged(true);
        check(!paused && broadcasts == 1, "broadcast never repeats on wake");
        request = compat.Request(true);
        input++;
        await request;
        check(!paused && broadcasts == 1, "input cancels delayed broadcast");
        request = compat.Request(true);
        compat.Cancel();
        await request;
        check(!paused && broadcasts == 1, "reopen cancels delayed broadcast");
        request = compat.Request(true);
        await compat.DisplayChanged(false);
        await request;
        check(!paused && broadcasts == 1, "already off cancels delayed broadcast");
        input = null;
        await compat.Request(true);
        check(!paused && broadcasts == 1, "unknown input prevents delayed broadcast");
    }
}
