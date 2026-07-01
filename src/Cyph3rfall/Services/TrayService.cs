using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Cyph3rfall;

namespace Cyph3rfall.Services;

/// <summary>
/// Manages the system tray icon and context menu.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly StartupService _startup;
    private readonly NotifyIcon _notify;
    private ToolStripMenuItem? _launchAtLoginItem;

    public event EventHandler? StartNowRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayService(StartupService startup)
    {
        _startup = startup;

        _notify = new NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "Cyph3rfall",
            Visible = true,
            ContextMenuStrip = BuildContextMenu()
        };

        _notify.MouseClick += OnMouseClick;
    }

    // ── Left-click: start rain ───────────────────────────────────────────────

    private void OnMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            StartNowRequested?.Invoke(this, EventArgs.Empty);
    }

    // ── Context menu ─────────────────────────────────────────────────────────

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Opening += OnMenuOpening;

        menu.Items.Add(new ToolStripMenuItem("Start Now", null,
            (_, _) => StartNowRequested?.Invoke(this, EventArgs.Empty))
        { Font = new Font(SystemFonts.MenuFont!, FontStyle.Bold) });

        menu.Items.Add(new ToolStripSeparator());

        _launchAtLoginItem = new ToolStripMenuItem("Launch at Login", null,
            (_, _) => ToggleLaunchAtLogin());
        menu.Items.Add(_launchAtLoginItem);

        menu.Items.Add(new ToolStripMenuItem("Settings…", null,
            (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty)));

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(new ToolStripMenuItem("Quit Cyph3rfall", null,
            (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty)));

        return menu;
    }

    private void OnMenuOpening(object? sender, CancelEventArgs e)
    {
        if (_launchAtLoginItem is not null)
            _launchAtLoginItem.Checked = _startup.IsEnabled();
    }

    private void ToggleLaunchAtLogin()
    {
        _startup.SetEnabled(!_startup.IsEnabled());
    }

    // ── Icon ─────────────────────────────────────────────────────────────────

    private static Icon CreateTrayIcon()
    {
        // Renders a small green "3" on a black rounded background, matching the
        // Cyph3rfall brand color (#00e014). Replace with a proper .ico resource
        // before shipping.
        using var bmp = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.Black);
            g.FillEllipse(bgBrush, 0, 0, 15, 15);

            using var font = new Font("Consolas", 9f, FontStyle.Bold, GraphicsUnit.Point);
            using var textBrush = new SolidBrush(Color.FromArgb(0x00, 0xE0, 0x14));
            var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString("Ξ", font, textBrush, new RectangleF(0, 0, 16, 16), sf);
        }

        nint hIcon = bmp.GetHicon();
        try
        {
            // Clone the icon so we own the handle rather than the Bitmap.
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    // ── IDisposable ──────────────────────────────────────────────────────────

    public void Dispose()
    {
        _notify.Visible = false;
        _notify.Dispose();
    }
}
