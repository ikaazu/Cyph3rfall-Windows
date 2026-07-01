using System.Windows;
using System.Windows.Interop;
using Cyph3rfall;

namespace Cyph3rfall.Services;

/// <summary>
/// Registers a single global hotkey (WM_HOTKEY) and raises Triggered when
/// pressed from any foreground app. Ported in spirit from the macOS app's
/// HotkeyManager.swift (Carbon RegisterEventHotKey); Win32's RegisterHotKey
/// is simpler — no Accessibility permission is required on Windows.
///
/// Hosts its own invisible 0x0 window purely to receive the WM_HOTKEY
/// message via HwndSource — the app has no visible main window under
/// ShutdownMode="OnExplicitShutdown".
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0xC7F5; // arbitrary app-unique id

    private readonly Window _messageWindow;
    private HwndSource? _source;
    private bool _isRegistered;

    public event Action? Triggered;

    public HotkeyService()
    {
        _messageWindow = new Window
        {
            Width = 0,
            Height = 0,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Visibility = Visibility.Hidden,
        };
        _messageWindow.Show();
        _messageWindow.Hide();

        var handle = new WindowInteropHelper(_messageWindow).EnsureHandle();
        _source = HwndSource.FromHwnd(handle);
        _source?.AddHook(WndProc);
    }

    /// <summary>
    /// Registers the hotkey. Returns false (and does not throw) if the
    /// combination is already claimed by another application.
    /// </summary>
    public bool Register(int virtualKey, uint modifiers)
    {
        Unregister();
        if (virtualKey < 0 || _source is null) return false;

        var handle = new WindowInteropHelper(_messageWindow).Handle;
        _isRegistered = NativeMethods.RegisterHotKey(handle, HotkeyId,
            modifiers | NativeMethods.MOD_NOREPEAT, (uint)virtualKey);
        return _isRegistered;
    }

    public void Unregister()
    {
        if (!_isRegistered) return;
        var handle = new WindowInteropHelper(_messageWindow).Handle;
        NativeMethods.UnregisterHotKey(handle, HotkeyId);
        _isRegistered = false;
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Triggered?.Invoke();
            handled = true;
        }
        return nint.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source?.RemoveHook(WndProc);
        _source = null;
        _messageWindow.Close();
    }
}
