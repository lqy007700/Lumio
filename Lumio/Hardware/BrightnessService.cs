#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Lumio.Hardware;

// Discover, TrySet and Dispose run on the same serial worker.
internal sealed class BrightnessService : IDisposable
{
    private readonly List<BrightnessDevice> _devices = new();
    private bool _disposed;

    public IReadOnlyList<BrightnessDevice> Discover()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(BrightnessService));

        ReleaseDevices();
        IReadOnlyList<DisplayTarget> targets;
        try
        {
            targets = DisplayTarget.Enumerate();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine(ex);
            return Array.Empty<BrightnessDevice>();
        }

        foreach (var target in targets)
        {
            try
            {
                var device = target.IsInternal ? WmiBrightness.Open(target) : DdcBrightness.Open(target);
                if (device != null)
                    _devices.Add(device);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // An unavailable provider or a disconnected monitor affects only this screen.
                Debug.WriteLine(ex);
            }
        }

        return _devices.ToArray();
    }

    public void Dispose()
    {
        _disposed = true;
        ReleaseDevices();
    }

    private void ReleaseDevices()
    {
        foreach (var device in _devices)
            device.Invalidate();
        _devices.Clear();
    }
}

internal sealed class BrightnessDevice
{
    private readonly DisplayTarget _target;
    private Func<int, int?>? _apply;
    private IDisposable? _resource;

    internal BrightnessDevice(DisplayTarget target, int value, Func<int, int?> apply, IDisposable? resource = null)
    {
        _target = target;
        Value = value;
        _apply = apply;
        _resource = resource;
    }

    public string Id => _target.Id;
    public string ScreenName => _target.ScreenName;
    public string Name => _target.Name;
    public int Value { get; private set; }

    public bool TrySet(int value)
    {
        if (_apply == null)
            return false;

        try
        {
            // A hot-plug can reassign a GDI name before the queued refresh runs.
            if (!_target.IsCurrent())
                return false;

            int? applied = _apply(Math.Max(0, Math.Min(100, value)));
            if (!applied.HasValue)
                return false;

            Value = applied.Value;
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine(ex);
            return false;
        }
    }

    internal void Invalidate()
    {
        _apply = null;
        _resource?.Dispose();
        _resource = null;
    }
}
