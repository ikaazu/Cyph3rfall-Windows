using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Cyph3rfall.Models;
using Cyph3rfall.Rendering;

namespace Cyph3rfall.Windows;

/// <summary>
/// Covers one screen with a borderless, topmost, black window hosting a
/// RainCanvas. Dismisses on the first input after a short settle delay.
/// Ported from the macOS app's FullScreenWindow.swift (one instance here
/// corresponds to one of its per-screen NSWindows).
/// </summary>
public partial class RainWindow : Window
{
    public RainCanvas Canvas { get; }

    private readonly DispatcherTimer _armTimer;
    private bool _armed;

    /// <summary>Raised on the first input event after the settle delay.</summary>
    public event EventHandler? DismissRequested;

    public RainWindow(Rect screenBounds, Cyph3rfallSettings settings)
    {
        InitializeComponent();

        Left = screenBounds.X;
        Top = screenBounds.Y;
        Width = screenBounds.Width;
        Height = screenBounds.Height;

        Canvas = new RainCanvas { Settings = settings, Opacity = 0 };
        Content = Canvas;

        PreviewMouseMove += OnInput;
        PreviewMouseDown += OnInput;
        PreviewKeyDown += OnInput;
        PreviewMouseWheel += OnInput;

        // Settle delay before arming dismiss — avoids the activation event
        // (window appearing under the cursor) triggering instant dismissal.
        _armTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _armTimer.Tick += (_, _) =>
        {
            _armed = true;
            _armTimer.Stop();
        };
    }

    public void ShowAndFadeIn()
    {
        Show();
        _armTimer.Start();

        var anim = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.5))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        Canvas.BeginAnimation(OpacityProperty, anim);
    }

    public void FadeOutAndClose(Action onComplete)
    {
        _armTimer.Stop();

        var anim = new DoubleAnimation(Canvas.Opacity, 0, TimeSpan.FromSeconds(0.8))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        anim.Completed += (_, _) =>
        {
            Close();
            onComplete();
        };
        Canvas.BeginAnimation(OpacityProperty, anim);
    }

    private void OnInput(object sender, InputEventArgs e)
    {
        if (!_armed) return;
        DismissRequested?.Invoke(this, EventArgs.Empty);
    }
}
