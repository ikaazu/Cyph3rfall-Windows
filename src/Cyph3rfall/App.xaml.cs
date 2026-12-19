using System.Windows;
using Cyph3rfall.Services;
using Cyph3rfall.Windows;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace Cyph3rfall;

public partial class App : Application
{
    private SingleInstanceService? _singleInstance;
    private TrayService? _trayService;
    private SettingsService? _settingsService;
    private RainSessionService? _rainSession;
    private IdleWatcherService? _idleWatcher;
    private HotkeyService? _hotkeyService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var command = SaverCommand.Parse(e.Args);
        if (command.Mode != "tray")
        {
            RunSaver(command);
            return;
        }

        _singleInstance = new SingleInstanceService("Cyph3rfall-7F2A9D4E-6B31-4C88-9E12-3F5A8D0C1B76");
        if (!_singleInstance.TryAcquire())
        {
            // Another instance is already running — exit silently.
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _rainSession = new RainSessionService();
        _idleWatcher = new IdleWatcherService();
        _hotkeyService = new HotkeyService();
        var startupService = new StartupService();

        _rainSession.SessionEnded += (_, _) => ResumeIdleWatch();
        _idleWatcher.Idle += StartRainNow;
        _hotkeyService.Triggered += StartRainNow;

        _trayService = new TrayService(startupService);
        _trayService.ExitRequested += (_, _) => Shutdown();
        _trayService.StartNowRequested += (_, _) => StartRainNow();
        _trayService.SettingsRequested += (_, _) => OpenSettings();

        var initial = _settingsService.Load();
        _idleWatcher.Start(initial.IdleTimeoutSeconds);
        if (initial.HotkeyVirtualKey >= 0)
            _hotkeyService.Register(initial.HotkeyVirtualKey, initial.HotkeyModifiers);
    }

    private void StartRainNow()
    {
        if (_rainSession is null || _settingsService is null) return;
        if (_rainSession.IsActive) return;

        // No point polling for idle while the rain is already showing.
        _idleWatcher?.Stop();
        _rainSession.Start(_settingsService.Load());
    }

    private void ResumeIdleWatch()
    {
        if (_idleWatcher is null || _settingsService is null) return;
        _idleWatcher.ResetFireState();
        _idleWatcher.Start(_settingsService.Load().IdleTimeoutSeconds);
    }

    private void OpenSettings()
    {
        if (_settingsService is null || _rainSession is null || _hotkeyService is null) return;

        var window = new SettingsWindow(_settingsService.Load());
        bool? accepted = window.ShowDialog();

        if (accepted != true || window.Result is not { } newSettings) return;


        if (_rainSession.IsActive)
            _rainSession.UpdateSettings(newSettings);

        if (newSettings.HotkeyVirtualKey >= 0)
        {
            bool registered = _hotkeyService.Register(newSettings.HotkeyVirtualKey, newSettings.HotkeyModifiers);
            if (!registered)
            {
                MessageBox.Show("That keyboard shortcut is already in use by another application.",
                    "Cyph3rfall", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        else
        {
            _hotkeyService.Unregister();
        }

        if (!_rainSession.IsActive)
        {
            _idleWatcher?.Stop();
            _idleWatcher?.Start(newSettings.IdleTimeoutSeconds);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _rainSession?.Stop();
        _idleWatcher?.Stop();
        _hotkeyService?.Dispose();
        _trayService?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
