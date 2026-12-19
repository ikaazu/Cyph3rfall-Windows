using System.Runtime.InteropServices;

namespace Cyph3rfall;

/// <summary>
/// All Win32 P/Invoke declarations, isolated here so the rest of the code stays clean.
/// </summary>
internal static class NativeMethods
{
    // ── Icon handle cleanup ──────────────────────────────────────────────────

    // Required to free the GDI icon handle returned by Bitmap.GetHicon()
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(nint hIcon);

    // ── Physical monitor window placement ───────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(nint handle, out WindowRect rect);

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(
        nint hWnd,
        nint hWndInsertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    // ── Global hotkey modifiers (RegisterHotKey fsModifiers) ─────────────────
    public const uint MOD_ALT      = 0x0001;
    public const uint MOD_CONTROL  = 0x0002;
    public const uint MOD_SHIFT    = 0x0004;
    public const uint MOD_WIN      = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    public const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(nint hWnd, int id);

    // ── Idle detection ────────────────────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
}
