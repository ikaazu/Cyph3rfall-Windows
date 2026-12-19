using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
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
    private readonly Rectangle _deviceBounds;
    private bool _armed, _closing;

    /// <summary>Raised on the first input event after the settle delay.</summary>
    public event EventHandler? DismissRequested;

    public RainWindow(Rectangle deviceBounds, Cyph3rfallSettings settings)
    {
        InitializeComponent();
        _deviceBounds = deviceBounds;

        // The HWND is positioned in physical monitor coordinates immediately
        // before it becomes visible. WPF's Left/Top/Width/Height are DIPs and
        // cannot safely consume Screen.Bounds on mixed-DPI desktops.
        Left = 0;
        Top = 0;
        Width = 1;
        Height = 1;

        Canvas = new RainCanvas { Settings = settings, Opacity = 0 };
        Content = Canvas;

        PreviewMouseMove += OnInput;
        PreviewTouchDown += (_, _) => DismissRequested?.Invoke(this, EventArgs.Empty);
        Closing += (_, e) =>
        {
            if (!_closing) { e.Cancel = true; Dispatcher.InvokeAsync(() => DismissRequested?.Invoke(this, EventArgs.Empty)); }
        };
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
        PlaceOnMonitor();
        _armTimer.Start();

        var anim = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.5))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        Canvas.BeginAnimation(OpacityProperty, anim);
    }

    private void PlaceOnMonitor()
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        if (!NativeMethods.SetWindowPos(
                handle,
                nint.Zero,
                _deviceBounds.X,
                _deviceBounds.Y,
                _deviceBounds.Width,
                _deviceBounds.Height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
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
            _closing = true;
            Close();
            onComplete();
        };
        Canvas.BeginAnimation(OpacityProperty, anim);
    }

    private void OnInput(object sender, InputEventArgs e)
    {
        if (!_armed && e is MouseEventArgs && e is not MouseButtonEventArgs && e is not MouseWheelEventArgs) return;
        DismissRequested?.Invoke(this, EventArgs.Empty);
    }
}
