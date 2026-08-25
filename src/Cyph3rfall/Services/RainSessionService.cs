using System.Windows;
using System.Windows.Media;
using Cyph3rfall.Models;
using Cyph3rfall.Rendering;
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
    private readonly FixedStepFrameScheduler _frameScheduler = new();
    private bool _isActive;
    private bool _stopping;

    public bool IsActive => _isActive;

    /// <summary>Raised once every window has finished its fade-out and closed.</summary>
    public event EventHandler? SessionEnded;

    public void Start(Cyph3rfallSettings settings)
    {
        if (_isActive) return;
        _isActive = true;
        _stopping = false;
        _frameScheduler.Reset();

        IEnumerable<System.Windows.Forms.Screen> screens = settings.PrimaryDisplayOnly
            ? System.Windows.Forms.Screen.PrimaryScreen is { } primary
                ? [primary]
                : []
            : System.Windows.Forms.Screen.AllScreens;

        foreach (var screen in screens)
        {
            var window = new RainWindow(screen.Bounds, settings);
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
        int steps = _frameScheduler.Advance(args.RenderingTime);
        if (steps == 0) return;

        for (int step = 0; step < steps; step++)
        {
            foreach (var w in _windows)
                w.Canvas.Tick(_frameScheduler.StepSeconds);
        }

        foreach (var w in _windows)
            w.Canvas.InvalidateVisual();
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
