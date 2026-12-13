using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Lumio;

internal partial class PanelWindow : Window
{
    private readonly PanelViewModel _vm;
    private Preferences Prefs => _vm.Prefs;
    private readonly int[] _levels = [10, 24, 34, 44, 54, 72, 88, 100];
    private readonly Dictionary<int, BitmapImage> _images = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _toast = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly ScreenOffGuard _screenOff;
    private (IntPtr Registration, HwndSourceHook Hook) _powerNotification;
    private long _end;
    private IInputElement? _previous;
    private readonly bool _simulate;
    public long HiddenAt { get; private set; }
    public bool IsExiting { get; set; }
    public PanelWindow(PanelViewModel vm, bool simulate = false)
    {
        _vm = vm; _simulate = simulate;
        _screenOff = simulate
            ? new ScreenOffGuard(_ => true, () => 1, vm.PauseRefresh)
            : new ScreenOffGuard(mode => Desktop.PowerOff(this, mode), Desktop.LastInputTime, vm.PauseRefresh);
        InitializeComponent();
        VersionLabel.Text = $"Lumio  {Updates.Current}";
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            Desktop.MakeToolWindow(handle, false);
            if (!_simulate)
                _powerNotification = Desktop.ObserveDisplayPower(handle, on =>
                    Dispatcher.InvokeAsync(() => _screenOff.DisplayChanged(on)));
        };
        Closed += (_, _) =>
        {
            _updateTask?.Cancel();
            if (_powerNotification.Registration != 0) Desktop.UnregisterPowerSettingNotification(_powerNotification.Registration);
            _screenOff.Cancel();
        };
        DataContext = vm;
        EnableTrackDrag(BrightnessBar);
        EnableTrackDrag(WarmthBar);
        EnableTrackDrag(SceneLevel);
        EnableTrackDrag(SceneWarmth);
        BuildScenes();
        ApplyTheme();
        Paint();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Brightness)) Paint();
            if (e.PropertyName == nameof(vm.ActiveScene)) MarkScene();
            else if (e.PropertyName is nameof(vm.Brightness) or nameof(vm.Eye) or nameof(vm.Warmth) or nameof(vm.Awake)) UpdateModified();
        };
        vm.Warning += Warn;
        _toast.Tick += (_, _) => { Toast.Visibility = Visibility.Collapsed; _toast.Stop(); };
        _timer.Tick += (_, _) => UpdateCountdown();
    }

    public void ApplyTheme()
    {
        bool dark = Prefs.IsDark();
        void Set(string key, string light, string night) => Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
        Set("Ink", "#20242E", "#F5F6FC"); Set("Muted", "#616A7C", "#B5BDCE");
        Set("Paper", "#F8F9FC", "#1F222B"); Set("Tile", "#FFFFFF", "#2D313E");
        Set("Line", "#17283046", "#15FFFFFF"); Set("Hover", "#18556482", "#18FFFFFF");
        Set("Off", "#CCD1DA", "#646A76"); Set("Soft", "#EEF1F6", "#393E4B");
        Set("SceneTrack", "#E9ECF2", "#151820"); Set("AccentInk", "#E36B12", "#FFA355");
        Set("Edge", "#DEFFFFFF", "#26FFFFFF");
    }
    private BitmapImage ImageFor(int level)
    {
        if (_images.TryGetValue(level, out var image)) return image;
        image = new BitmapImage(new Uri($"pack://application:,,,/Assets/Sky{level}.png"));
        image.Freeze();
        return _images[level] = image;
    }
    private void Paint()
    {
        var n = _vm.Brightness;
        int i = Math.Clamp(Array.FindIndex(_levels, l => l >= Math.Max(10, n)), 1, _levels.Length - 1);
        int lo = _levels[i-1], hi = _levels[i];
        Sky.Source = ImageFor(lo); Blend.Source = ImageFor(hi);
        Blend.Opacity = Math.Clamp((double)(n - lo) / (hi - lo), 0, 1);
        DuskShade.Opacity = Math.Clamp((38 - n) / 5.0, 0, 1);
        Resources["HeroInk"] = n < 35 ? Brushes.FloralWhite : new SolidColorBrush(Color.FromRgb(70,42,26));
    }
    public void Open(bool settings)
    {
        _screenOff.Cancel();
        var screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
        ApplyTheme();
        Desktop.PlacePanel(this, screen);
        if (!IsVisible) ShowPanel(SystemParameters.ClientAreaAnimation);
        Activate();
        if (settings) ShowSettings(this, new());
        else { CloseOverlay(); BrightnessBar.Focus(); }
        _ = _vm.RefreshAsync();
    }
    internal void ShowPanel(bool animate)
    {
        // A reused transparent window can expose its last frame as soon as Show runs.
        // Keep opacity stable and prepare the short slide before the first frame.
        var offset = new TranslateTransform();
        Surface.RenderTransform = offset;
        if (animate)
            offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7, 0, TimeSpan.FromMilliseconds(165))
                { DecelerationRatio = .9, FillBehavior = FillBehavior.Stop });
        Show();
    }
    public void Collapse()
    {
        CloseOverlay();
        HiddenAt = Environment.TickCount64;
        Hide();
    }
    private void LostActivation(object? sender, EventArgs e) { if (IsVisible && !IsExiting && !_simulate) Collapse(); }
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!IsExiting && IsLoaded) { e.Cancel = true; Dispatcher.InvokeAsync(Collapse); }
        base.OnClosing(e);
    }
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (SceneEditor.IsVisible) CancelScene(sender, e);
        else if (SceneManager.IsVisible || UpdatePanel.IsVisible) ShowSettings(sender, e);
        else if (Overlay.IsVisible) CloseOverlay(); else Collapse();
        e.Handled = true;
    }
    private void Warn(string message)
    {
        Notice.Text = message; Toast.Visibility = Visibility.Visible;
        _toast.Stop(); _toast.Start();
    }
    // A press anywhere on the track should continue dragging without a second click.
    private static void EnableTrackDrag(Slider slider)
    {
        void Update(MouseEventArgs e)
        {
            if (slider.Template.FindName("PART_Track", slider) is System.Windows.Controls.Primitives.Track track)
            {
                var point = e.GetPosition(track);
                double value = track.ValueFromPoint(point);
                if (double.IsFinite(value)) slider.SetCurrentValue(Slider.ValueProperty, Math.Round(Math.Clamp(value, 0, 100)));
            }
        }
        slider.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (slider.Template.FindName("PART_Track", slider) is System.Windows.Controls.Primitives.Track t && t.Thumb.IsMouseOver) return;
            slider.Focus(); slider.CaptureMouse(); Update(e); e.Handled = true;
        };
        slider.PreviewMouseMove += (_, e) => { if (slider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Update(e); };
        slider.PreviewMouseLeftButtonUp += (_, _) => { if (slider.IsMouseCaptured) slider.ReleaseMouseCapture(); };
    }
    private void AdjustWheel(object sender, MouseWheelEventArgs e)
    {
        if (Prefs.Wheel && e.Delta != 0) _vm.Brightness += Math.Sign(e.Delta) * 2;
        e.Handled = true;
    }
    private void More(object sender, RoutedEventArgs e) => _vm.Brightness += 5;
    private void Less(object sender, RoutedEventArgs e) => _vm.Brightness -= 5;
    private void ToggleEye(object sender, RoutedEventArgs e) => _vm.Eye = !_vm.Eye;
    private void ToggleAwake(object sender, RoutedEventArgs e) => _vm.Awake = !_vm.Awake;
    private void ShowDialogPanel(FrameworkElement content, string title)
    {
        CloseOverlay();
        _previous = Keyboard.FocusedElement;
        Heading.Text = title;
        Home.IsEnabled = false;
        Overlay.Visibility = content.Visibility = Visibility.Visible;
        CloseDialog.Focus();
    }
    private void CloseOverlay()
    {
        _timer.Stop();
        Overlay.Visibility = UpdatePanel.Visibility = SceneManager.Visibility = SceneEditor.Visibility = Settings.Visibility = WarmthPanel.Visibility = Picker.Visibility = Countdown.Visibility = Visibility.Collapsed;
        Home.IsEnabled = true;
        if (_previous != null && IsActive) Keyboard.Focus(_previous);
        _previous = null;
    }
    private void Dismiss(object sender, RoutedEventArgs e) { CloseOverlay(); e.Handled = true; }
    private void Option(Panel host, string label, bool selected, Action run)
    {
        var b = new Button { Content = label, FontSize = 13, MinHeight = 32, Margin = new Thickness(1) };
        if (selected) { b.Background = new SolidColorBrush(Color.FromRgb(47,116,217)); b.Foreground = Brushes.White; }
        b.Click += (_, _) => run(); host.Children.Add(b);
    }
    private void ShowScreens(object sender, RoutedEventArgs e)
    {
        Choices.Children.Clear();
        foreach (var d in _vm.Displays)
        {
            var label = $"{_vm.Displays.IndexOf(d)+1}   {d.Label}   {d.Level}%";
            Option(Choices, label, _vm.IsSelected(d), () => { _vm.Select(d); CloseOverlay(); });
        }
        ShowDialogPanel(Picker, "选择显示器");
    }
    private void ShowWarmth(object sender, RoutedEventArgs e) { ShowDialogPanel(WarmthPanel, "护眼模式"); WarmthBar.Focus(); }
    private void ShowDuration(object sender, RoutedEventArgs e)
    {
        Choices.Children.Clear();
        foreach (int m in new[] { 15, 30, 60, 120, 0 })
            Option(Choices, m == 0 ? "持续开启" : $"{m} 分钟", m == Prefs.Minutes, () => { _vm.SetMinutes(m); CloseOverlay(); });
        ShowDialogPanel(Picker, "常亮时长");
    }
    private void ShowSettings(object sender, RoutedEventArgs e)
    {
        Wheel.IsChecked = Prefs.Wheel;
        UseBroadcast.IsChecked = Prefs.BroadcastOff;
        AutoStart.IsChecked = !_simulate && Preferences.AutoStart();
        PopulateOptions(); ShowDialogPanel(Settings, "设置");
    }
    private void PopulateOptions()
    {
        Themes.Children.Clear(); Delays.Children.Clear();
        foreach (var (i, label) in new[] { "浅色", "深色", "跟随系统" }.Index())
            Option(Themes, label, Prefs.Theme == i, () => { Prefs.Theme = i; ApplyTheme(); _vm.SaveLater(); PopulateOptions(); });
        foreach (int delay in new[] { 3, 5, 10 })
            Option(Delays, $"{delay} 秒", Prefs.Delay == delay, () => { Prefs.Delay = delay; _vm.SaveLater(); PopulateOptions(); });
    }
    private void WheelClick(object sender, RoutedEventArgs e) { Prefs.Wheel = Wheel.IsChecked == true; _vm.SaveLater(); }
    private void BroadcastClick(object sender, RoutedEventArgs e) { Prefs.BroadcastOff = UseBroadcast.IsChecked == true; _vm.SaveLater(); }
    private void StartupClick(object sender, RoutedEventArgs e)
    {
        if (!_simulate && !Preferences.SetAutoStart(AutoStart.IsChecked == true))
        { AutoStart.IsChecked = Preferences.AutoStart(); Warn("无法修改开机启动设置"); }
    }
    private void Quit(object sender, RoutedEventArgs e) { IsExiting = true; Application.Current.Shutdown(); }
    internal void CancelScreenOff()
    {
        if (_timer.IsEnabled) CloseOverlay();
        _screenOff.Cancel();
    }

    private void StartCountdown(object sender, RoutedEventArgs e)
    {
        ShowDialogPanel(Countdown, "即将关闭所有显示器");
        PowerHint.Text = (_vm.Awake ? "本次常亮将结束。" : "") + "移动鼠标或按键可唤醒";
        Cancel.Focus();
        _end = Environment.TickCount64 + Prefs.Delay * 1000;
        UpdateCountdown(); _timer.Start();
    }
    private void UpdateCountdown()
    {
        var left = (_end - Environment.TickCount64 + 999) / 1000;
        if (left <= 0) { TurnOff(this, new()); return; }
        Seconds.Text = $"{left} 秒";
    }
    private async void TurnOff(object sender, RoutedEventArgs e)
    {
        if (!_timer.IsEnabled || !_simulate && !IsActive) { CloseOverlay(); return; }
        // Let the existing countdown timer drain any last scene fade or DDC transaction.
        // Keep cancellation available, and never queue a late power-off behind a stuck driver.
        if (_vm.BrightnessBusy)
        {
            var now = Environment.TickCount64;
            _end = Math.Min(_end, now);
            if (now - _end < 2000) { Seconds.Text = "正在准备"; return; }
            CloseOverlay(); Warn("显示器仍在响应，请稍后重试"); return;
        }
        if (_vm.Awake) _vm.Awake = false;
        if (_vm.Awake) { CloseOverlay(); return; }
        Collapse();
        if (!await _screenOff.Request(Prefs.BroadcastOff)) { Open(false); Warn("无法发送关屏请求"); }
    }
}
