using System.Windows;
using System.Windows.Media;
using Cyph3rfall.Models;
using Cyph3rfall.Windows;

namespace Cyph3rfall.Services;

/// <summary>
/// Owns every active RainWindow (one per screen) and drives them all from a
/// single shared render loop. Ported from the macOS app's recent optimization
/// in FullScreenWindow.swift: one CVDisplayLink ticks every view via
/// externalTick() instead of one display link per screen.
/// </summary>
public sealed class RainSessionService
{
    private readonly List<RainWindow> _windows = new();
    private bool _isActive;
    private bool _stopping;
    private TimeSpan? _lastFrameTime;
    private TimeSpan _lastRenderTime;

    private static readonly TimeSpan TargetFrameInterval = TimeSpan.FromSeconds(1.0 / 60.0);

    public bool IsActive => _isActive;

    /// <summary>Raised once every window has finished its fade-out and closed.</summary>
    public event EventHandler? SessionEnded;

    public void Start(Cyph3rfallSettings settings)
    {
        if (_isActive) return;
        _isActive = true;
        _stopping = false;
        _lastFrameTime = null;
        _lastRenderTime = TimeSpan.Zero;

        // NOTE: Screen.Bounds is in device pixels; Window.Left/Top/Width/Height
        // are in DIPs. This mapping is correct on uniform-DPI setups and should
        // be verified on real mixed-DPI multi-monitor hardware (see app.manifest
        // for the Per-Monitor V2 declaration this relies on).
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var bounds = screen.Bounds;
            var rect = new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);

            var window = new RainWindow(rect, settings);
            window.DismissRequested += OnAnyWindowDismissRequested;
            _windows.Add(window);
            window.ShowAndFadeIn();
        }

        CompositionTarget.Rendering += OnRendering;
    }

    /// <summary>Push updated settings into every active rain window.</summary>
    public void UpdateSettings(Cyph3rfallSettings settings)
    {
        foreach (var w in _windows)
            w.Canvas.Settings = settings;
    }

    private void OnAnyWindowDismissRequested(object? sender, EventArgs e)
    {
        if (_stopping) return;
        Stop();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var args = (RenderingEventArgs)e;

        double dt = _lastFrameTime is null
            ? 1.0 / 60.0
            : Math.Min((args.RenderingTime - _lastFrameTime.Value).TotalSeconds, 0.1);
        _lastFrameTime = args.RenderingTime;

        foreach (var w in _windows)
            w.Canvas.Tick(dt);

        if (args.RenderingTime - _lastRenderTime >= TargetFrameInterval)
        {
            _lastRenderTime = args.RenderingTime;
            foreach (var w in _windows)
                w.Canvas.InvalidateVisual();
        }
    }

    public void Stop()
    {
        if (!_isActive || _stopping) return;
        _stopping = true;
        _isActive = false;

        CompositionTarget.Rendering -= OnRendering;

        var closing = _windows.ToList();
        _windows.Clear();

        if (closing.Count == 0)
        {
            _stopping = false;
            SessionEnded?.Invoke(this, EventArgs.Empty);
            return;
        }

        int remaining = closing.Count;
        foreach (var w in closing)
        {
            w.FadeOutAndClose(() =>
            {
                remaining--;
                if (remaining == 0)
                {
                    _stopping = false;
                    SessionEnded?.Invoke(this, EventArgs.Empty);
                }
            });
        }
    }
}
