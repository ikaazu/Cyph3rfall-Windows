using System.Windows.Threading;
using Cyph3rfall;

namespace Cyph3rfall.Services;

/// <summary>
/// Polls system-wide idle time and fires Idle once the configured threshold
/// is crossed. Ported from the macOS app's IdleWatcher.swift.
/// </summary>
public sealed class IdleWatcherService
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private double _thresholdSeconds;
    private bool _didFire;

    public event Action? Idle;

    public IdleWatcherService()
    {
        _timer.Tick += (_, _) => Check();
    }

    /// <summary>Starts polling. A threshold &lt;= 0 means "never" — the watcher stays idle.</summary>
    public void Start(int thresholdSeconds)
    {
        Stop();
        if (thresholdSeconds <= 0) return;
        _thresholdSeconds = thresholdSeconds;
        _didFire = false;
        _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        _didFire = false;
    }

    /// <summary>Call after the rain session ends so the watcher can fire again next time.</summary>
    public void ResetFireState() => _didFire = false;

    public static TimeSpan GetSystemIdleTime()
    {
        var info = new NativeMethods.LASTINPUTINFO
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.LASTINPUTINFO>()
        };
        if (!NativeMethods.GetLastInputInfo(ref info)) return TimeSpan.Zero;

        uint tickCount = (uint)Environment.TickCount;
        return TimeSpan.FromMilliseconds(tickCount - info.dwTime);
    }

    private void Check()
    {
        double idleSeconds = GetSystemIdleTime().TotalSeconds;

        if (idleSeconds >= _thresholdSeconds && !_didFire)
        {
            _didFire = true;
            Idle?.Invoke();
        }
        else if (idleSeconds < _thresholdSeconds && _didFire)
        {
            _didFire = false;
        }
    }
}
