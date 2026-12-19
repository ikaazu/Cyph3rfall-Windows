using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Cyph3rfall.Rendering;
using Cyph3rfall.Services;
using Cyph3rfall.Windows;

namespace Cyph3rfall;

public readonly record struct SaverCommand(string Mode, nint Handle = 0)
{
    public static SaverCommand Parse(string[] args)
    {
        if (args.Length == 0) return new("c");
        var parts = string.Join(" ", args).Trim().ToLowerInvariant()
            .Split([' ', ':'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 1 or > 2 || !parts[0].StartsWith('/') && !parts[0].StartsWith('-'))
            return new("invalid");
        var mode = parts[0][1..];
        nint handle = 0;
        if (parts.Length == 2 && (!nint.TryParse(parts[1], out handle) || handle < 0))
            return new("invalid");
        return mode switch
        {
            "s" or "tray" when parts.Length == 1 => new(mode),
            "c" => new(mode, handle),
            "p" when handle != 0 => new(mode, handle),
            _ => new("invalid")
        };
    }
}

public partial class App
{
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private void RunSaver(SaverCommand command)
    {
        var settings = new SettingsService().Load();
        switch (command.Mode)
        {
            case "s":
                _rainSession = new();
                _rainSession.SessionEnded += (_, _) => Shutdown();
                _rainSession.Start(settings);
                Deactivated += (_, _) => _rainSession.Stop();
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
                Exit += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
                return;
            case "c":
                var dialog = new SettingsWindow(settings);
                if (IsWindow(command.Handle))
                    new WindowInteropHelper(dialog).Owner = command.Handle;
                dialog.ShowDialog();
                break;
            case "p" when IsWindow(command.Handle):
                try { if (ShowPreview(command.Handle)) return; }
                catch (System.ComponentModel.Win32Exception) { } // host closed during creation
                catch (InvalidOperationException) { }
                break;
        }
        Shutdown();
    }

    private void DisplayChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(() => _rainSession?.Stop());

    private bool ShowPreview(nint parent)
    {
        if (!GetClientRect(parent, out var bounds)) return false;
        var source = new HwndSource(new HwndSourceParameters("Cyph3rfall Preview",
            Math.Max(1,bounds.Right), Math.Max(1,bounds.Bottom))
        {
            ParentWindow = parent, WindowStyle = 0x50000000, // WS_CHILD | WS_VISIBLE
            PositionX = 0, PositionY = 0
        });
        var service = new SettingsService();
        var canvas = new RainCanvas { Settings = service.Load(), Width = 640, Height = 360 };
        source.SizeToContent = SizeToContent.Manual;
        source.RootVisual = new Viewbox { Stretch = Stretch.Fill, Child = canvas };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        int ticks = 0;
        timer.Tick += (_, _) =>
        {
            if (!IsWindow(parent) || !GetClientRect(parent, out var next))
            {
                source.Dispose();
                return;
            }
            if (bounds.Right != next.Right || bounds.Bottom != next.Bottom)
            {
                bounds = next;
                NativeMethods.SetWindowPos(source.Handle,0,0,0,next.Right,next.Bottom,0x14);
            }
            if (++ticks % 20 == 0)
            {
                var current = service.Load();
                if (canvas.Settings != current) canvas.Settings = current;
            }
            canvas.Tick(.05);
            canvas.InvalidateVisual();
        };
        source.Disposed += (_, _) => { timer.Stop(); Dispatcher.InvokeAsync(() => Shutdown()); };
        timer.Start();
        return true;
    }
}
