using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;

namespace Cyph3rfall.Services;

// Store monitor-relative physical pixels locally. Visual profiles can roam
// across computers, but window coordinates should stay on this machine.
internal sealed class SettingsPlacement
{
    internal sealed record Position(string Device, int X, int Y);
    private readonly string _path;
    private readonly Position? _saved;

    internal SettingsPlacement(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Cyph3rfall", "window.json");
        try
        {
            if (File.Exists(_path))
                _saved = JsonSerializer.Deserialize<Position>(File.ReadAllText(_path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
    }

    internal static System.Drawing.Point Resolve(Rectangle area, int width, int height, Position? saved)
    {
        int maxX = Math.Max(0, area.Width - width);
        int maxY = Math.Max(0, area.Height - height);
        return new(area.Left + Math.Clamp(saved?.X ?? maxX / 2, 0, maxX),
            area.Top + Math.Clamp(saved?.Y ?? maxY / 2, 0, maxY));
    }

    internal void Restore(Window window)
    {
        var helper = new WindowInteropHelper(window);
        if (!NativeMethods.GetWindowRect(helper.Handle, out var rect)) return;
        var previous = _saved == null ? null :
            Screen.AllScreens.FirstOrDefault(screen => screen.DeviceName == _saved.Device);
        var target = previous ?? (helper.Owner != 0
            ? Screen.FromHandle(helper.Owner) : Screen.FromPoint(System.Windows.Forms.Cursor.Position));
        var point = Resolve(target.WorkingArea, rect.Right - rect.Left, rect.Bottom - rect.Top,
            previous == null ? null : _saved);
        NativeMethods.SetWindowPos(helper.Handle, 0, point.X, point.Y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER);
    }

    internal void Remember(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0 || window.WindowState != WindowState.Normal || !NativeMethods.GetWindowRect(handle, out var rect)) return;
        var screen = Screen.FromHandle(handle);
        var area = screen.WorkingArea;
        var current = new Position(screen.DeviceName, rect.Left - area.Left, rect.Top - area.Top);
        if (_saved == current) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(current));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A read-only profile must never prevent the settings dialog from closing.
        }
    }
}
