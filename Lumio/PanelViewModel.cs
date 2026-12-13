using Lumio.Hardware;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace Lumio;

internal sealed class Display(Screen screen, BrightnessDevice? device, int number)
{
    internal Screen Screen { get; } = screen;
    internal BrightnessDevice? Hardware { get; set; } = device;
    internal string Id { get; } = device?.Id ?? screen.DeviceName;
    internal string Name { get; } = device?.Name ?? $"显示器 {number}";
    internal int Level { get; set; } = device?.Value ?? 100;
    internal FilterWindow? Filter { get; set; }
    internal int? SceneIndex { get; set; }
    internal bool Writing { get; set; }
    internal int Revision { get; set; }
    internal string Label => Hardware == null ? Name + " · 软件调光" : Name;
}

internal sealed class PanelViewModel : INotifyPropertyChanged, IDisposable
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? Warning;
    public readonly Preferences Prefs;
    private readonly bool _simulate;
    private readonly BrightnessService _service = new();
    private readonly SemaphoreSlim _gate = new(1);
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private long? _deadline;
    private bool _disposed, _awake, _refreshing, _refreshAgain, _refreshPaused;
    private Display? _current;
    private readonly DispatcherTimer _fade = new() { Interval = TimeSpan.FromMilliseconds(24) };
    private int _from, _to;
    private long _started;
    public int? ActiveScene => _current?.SceneIndex;
    public bool SceneModified => ActiveScene is int index && !Matches(Prefs.Scenes[index]);
    private bool Matches(Scene s) => (_fade.IsEnabled ? _to : Brightness) == s.Brightness && Eye == s.Eye &&
        (!Eye || Warmth == s.Warmth) && Awake == s.Awake && (!Awake || Prefs.Minutes == s.Minutes);

    public void SwapScenes(int a, int b)
    {
        (Prefs.Scenes[a], Prefs.Scenes[b]) = (Prefs.Scenes[b], Prefs.Scenes[a]);
        foreach (var d in Displays)
            d.SceneIndex = d.SceneIndex == a ? b : d.SceneIndex == b ? a : d.SceneIndex;
        Changed(nameof(ActiveScene)); SaveLater();
    }

    public void ApplyScene(int index, bool animate)
    {
        if (!Ready || _current == null) return;
        var scene = Prefs.Scenes[index];
        _fade.Stop();
        _current.SceneIndex = index;
        Prefs.Warmth = scene.Warmth;
        Eye = scene.Eye;
        Changed(nameof(WarmLabel)); Changed(nameof(Warmth));
        Prefs.Minutes = scene.Minutes;
        Awake = scene.Awake;
        _from = Brightness; _to = scene.Brightness;
        if (animate && _from != _to)
        {
            _started = Environment.TickCount64;
            _fade.Start();
        }
        else SetLevel(_to);
        Changed(nameof(ActiveScene));
        CheckPendingRefresh();
    }

    private void FadeStep()
    {
        double t = Math.Min(1, (Environment.TickCount64 - _started) / 240.0);
        if (t >= 1) _fade.Stop();
        SetLevel((int)Math.Round(_from + (_to - _from) * t * (2 - t)));
        CheckPendingRefresh();
    }
    private void CheckPendingRefresh()
    {
        if (!_refreshPaused && _refreshAgain && !BrightnessBusy)
        {
            _refreshAgain = false;
            _ = RefreshAsync(true);
        }
    }
    private void FinishFade()
    {
        if (!_fade.IsEnabled) return;
        _fade.Stop(); SetLevel(_to);
    }

    internal bool BrightnessBusy => _refreshing || _fade.IsEnabled || Displays.Any(d => d.Writing);
    internal bool RefreshPending => _refreshAgain;

    internal void PauseRefresh(bool pause)
    {
        _refreshPaused = pause;
        if (!pause) CheckPendingRefresh();
    }

    public List<Display> Displays { get; } = new();
    public string DisplayName => _current?.Label ?? "正在检测显示器…";
    public bool Ready => _current != null && !_refreshing;
    public bool HasDisplay => _current != null;
    public string ToolTip => _current == null ? "Lumio" : $"Lumio · {DisplayName}  {Brightness}%";
    public int Brightness
    {
        get => _current?.Level ?? 72;
        set
        {
            bool interrupted = _fade.IsEnabled;
            _fade.Stop(); SetLevel(value);
            if (interrupted) { Changed(nameof(ActiveScene)); CheckPendingRefresh(); }
        }
    }
    private void SetLevel(int value)
    {
        value = Math.Clamp(value, 0, 100);
        if (!Ready || _current is not { } d || value == d.Level) return;
        d.Level = value;
        d.Revision++;
        Changed(nameof(Brightness));
        if (d.Hardware == null || _simulate) ApplyFilters();
        else if (!d.Writing) WriteLatest(d);
    }
    public int Warmth
    {
        get => Prefs.Warmth;
        set { Prefs.Warmth = Math.Clamp(value, 0, 100); Eye = true; Changed(nameof(Warmth)); Changed(nameof(WarmLabel)); }
    }
    public string WarmLabel => $"暖色强度 {Warmth}%";
    public bool Eye
    {
        get => Prefs.Eye;
        set { Prefs.Eye = value; ApplyFilters(); Changed(nameof(Eye)); SaveLater(); }
    }
    public bool Awake
    {
        get => _awake;
        set
        {
            if (!_simulate && !Desktop.StayAwake(value)) { Warning?.Invoke("无法更改屏幕常亮状态"); Changed(nameof(Awake)); return; }
            _awake = value;
            _deadline = value && Prefs.Minutes > 0 ? Environment.TickCount64 + Prefs.Minutes * 60_000L : null;
            _clock.IsEnabled = _deadline.HasValue;
            Changed(nameof(Awake)); Changed(nameof(TimeLabel));
        }
    }
    public string TimeLabel
    {
        get
        {
            if (_deadline is not long end) return Prefs.Minutes == 0 ? "持续开启" : $"持续 {Prefs.Minutes} 分钟";
            var seconds = Math.Max(0, (end - Environment.TickCount64 + 999) / 1000);
            return $"剩余 {seconds / 60:00}:{seconds % 60:00}";
        }
    }
    public void SetMinutes(int minutes)
    {
        Prefs.Minutes = minutes;
        if (Awake) Awake = true;
        Changed(nameof(TimeLabel)); SaveLater();
    }
    public PanelViewModel(Preferences prefs, bool simulate = false)
    {
        Prefs = prefs; _simulate = simulate;
        _fade.Tick += (_, _) => FadeStep();
        _save.Tick += (_, _) => SaveNow();
        _clock.Tick += (_, _) => Tick(Environment.TickCount64);
    }
    internal void Tick(long now)
    {
        if (_deadline <= now) Awake = false;
        else Changed(nameof(TimeLabel));
    }
    private void Changed(string property) => PropertyChanged?.Invoke(this, new(property));
    public void SaveLater() { if (!_simulate) { _save.Stop(); _save.Start(); } }
    private void SaveNow()
    {
        _save.Stop();
        if (!_simulate && !Prefs.Save()) Warning?.Invoke("未能保存设置，请检查文件权限");
    }
    public bool IsSelected(Display display) => _current == display;
    public void Select(Display? display)
    {
        if (display != null && !Displays.Contains(display)) return;
        FinishFade();
        _current = display;
        Changed(nameof(HasDisplay));
        Changed(nameof(ActiveScene));
        if (display != null && display.Id != Prefs.LastDisplay) { Prefs.LastDisplay = display.Id; SaveLater(); }
        Changed(nameof(DisplayName)); Changed(nameof(Brightness)); Changed(nameof(Ready));
    }

    // Coalesce slider events while a potentially slow monitor transaction is in flight.
    private async void WriteLatest(Display display)
    {
        display.Writing = true;
        try
        {
            while (!_disposed && Displays.Contains(display) && display.Hardware is { } device)
            {
                await _gate.WaitAsync();
                int revision = display.Revision, requested = display.Level;
                bool success;
                try
                {
                    if (_disposed || !Displays.Contains(display)) return;
                    success = await Task.Run(() => device.TrySet(requested));
                }
                finally { _gate.Release(); }
                if (_disposed || !Displays.Contains(display)) return;
                if (!success)
                {
                    if (_current == display) _fade.Stop();
                    display.SceneIndex = null;
                    if (_current == display) Changed(nameof(ActiveScene));
                    display.Hardware = null;
                    display.Level = 100;
                    Changed(nameof(DisplayName)); Changed(nameof(Brightness));
                    Warning?.Invoke("硬件调节失败，已切换为软件调光");
                    break;
                }
                if (revision == display.Revision)
                {
                    display.Level = device.Value;
                    if (_current == display) Changed(nameof(Brightness));
                    break;
                }
                await Task.Delay(30);
            }
        }
        finally
        {
            display.Writing = false;
            CheckPendingRefresh();
        }
    }

    public async Task RefreshAsync(bool topologyChanged = false)
    {
        if (_disposed) return;
        if (_refreshPaused || BrightnessBusy)
        {
            _refreshAgain |= topologyChanged;
            return;
        }
        if (_simulate) return;
        _refreshing = true; Changed(nameof(Ready));
        await _gate.WaitAsync();
        try
        {
            if (_disposed) return;
            var devices = await Task.Run(_service.Discover);
            if (_disposed) return;
            var previous = Displays.ToArray();
            Displays.Clear();
            foreach (var screen in Screen.AllScreens.OrderByDescending(s => s.Primary))
            {
                var device = devices.FirstOrDefault(d => d.ScreenName == screen.DeviceName);
                var old = previous.FirstOrDefault(d => d.Screen.DeviceName == screen.DeviceName);
                // Keep an active software filter until reset, even when DDC becomes available again.
                bool keepDim = !topologyChanged && old is { Hardware: null, Level: < 100 };
                var display = new Display(screen, keepDim ? null : device, Displays.Count + 1);
                if (old?.Id == display.Id) display.SceneIndex = old.SceneIndex;
                if (keepDim) display.Level = old!.Level;
                if (!topologyChanged && old?.Screen.Bounds == screen.Bounds) { display.Filter = old.Filter; old.Filter = null; }
                Displays.Add(display);
            }
            foreach (var old in previous) old.Filter?.Close();
            Select(Displays.FirstOrDefault(d => d.Id == Prefs.LastDisplay) ?? Displays.FirstOrDefault());
            ApplyFilters();
        }
        finally { _gate.Release(); _refreshing = false; Changed(nameof(Ready)); }
        if (_refreshAgain) { _refreshAgain = false; await RefreshAsync(true); }
    }
    private void ApplyFilters()
    {
        if (_simulate || _disposed) return;
        foreach (var d in Displays)
        {
            double dim = d.Hardware == null ? (100 - d.Level) * .0075 : 0;
            double warmth = Eye ? Warmth * .0032 : 0;
            if (dim == 0 && warmth == 0) { if (d.Filter?.IsLoaded == true) d.Filter.Close(); d.Filter = null; continue; }
            (d.Filter ??= new FilterWindow()).Apply(d.Screen, dim, warmth);
        }
    }
    public void Dispose()
    {
        _disposed = true;
        if (_save.IsEnabled) SaveNow();
        _fade.Stop(); _clock.Stop();
        if (Awake) Awake = false;
        foreach (var d in Displays) if (d.Filter?.IsLoaded == true) d.Filter.Close();
        if (_gate.Wait(0)) { _service.Dispose(); _gate.Release(); }
        // If a driver is blocked, process teardown will release remaining handles.
    }
}
