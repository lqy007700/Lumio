using System;
using System.Threading.Tasks;

namespace Lumio;

// Runs on the panel dispatcher. Only a confirmed off -> on transition can cause a retry.
internal sealed class ScreenOffGuard(Func<bool, bool> powerOff, Func<uint?> lastInput, Action<bool> pauseRefresh)
{
    private const int WakeWindowMs = 5000;
    private int _generation;
    private bool _pending, _off, _preparing, _broadcast;
    private long _started;
    private uint? _input;

    internal async Task<bool> Request(bool broadcast = false)
    {
        Cancel();
        _broadcast = _preparing = broadcast;
        _input = lastInput();
        _started = Environment.TickCount64;
        _pending = true;
        _off = false;
        pauseRefresh(true);
        if (broadcast)
        {
            int generation = ++_generation;
            await Task.Delay(400);
            if (generation != _generation) return true;
            // Never send a stale request after a UI stall, resume or fresh input.
            if (Environment.TickCount64 - _started > 1500 || _input is not uint before || lastInput() != before)
            {
                Cancel();
                return true;
            }
            _preparing = false;
        }
        return Send();
    }

    private bool Send()
    {
        int generation = ++_generation;
        if (!powerOff(_broadcast)) { Cancel(); return false; }
        _ = AwaitConfirmation(generation);
        return true;
    }

    private async Task AwaitConfirmation(int generation)
    {
        await Task.Delay(WakeWindowMs);
        // Missing or unsupported power notifications must never trigger a blind retry.
        if (generation == _generation) Cancel();
    }

    internal async Task DisplayChanged(bool on)
    {
        if (!_pending) return;
        if (_preparing)
        {
            if (!on) Cancel();
            return;
        }
        if (!on)
        {
            // Invalidate the confirmation timeout or a delayed retry for an earlier wake.
            ++_generation;
            _off = true;
            return;
        }
        if (!_off) return;
        _off = false;
        if (!_broadcast && _input is uint before && Environment.TickCount64 - _started < WakeWindowMs && lastInput() == before)
        {
            int generation = _generation;
            // The wake notification can precede the input that caused it.
            await Task.Delay(350);
            if (generation != _generation || _off) return;
            _input = null; // At most one retry, even if another app keeps the screen awake.
            if (Environment.TickCount64 - _started < WakeWindowMs && lastInput() == before)
            {
                Send();
                return;
            }
        }
        Cancel();
    }

    internal void Cancel()
    {
        if (!_pending) return;
        ++_generation;
        _pending = _off = _preparing = false;
        _input = null;
        pauseRefresh(false);
    }
}
