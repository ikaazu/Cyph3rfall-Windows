CYPH3RFALL   /   Windows x64   /   1.0
Greg Stock
https://cyph3rfall.app  |  dev@cyph3rfall.app

Windows 11 x64. Includes the .NET runtime. Administrator access is needed
for installation. Download official builds from GitHub Releases.

INSTALL
1. Extract the ZIP to a local folder. Close Screen Saver Settings.
   If the old tray app runs at login, turn off its Launch at Login and quit it.
2. Right-click Install.cmd and choose Run as administrator. It copies only
   Cyph3rfall.scr to %SystemRoot%\System32. You can also copy it there manually.
   This build is unsigned. Windows may show a publisher warning.
3. Search Start for "Change screen saver". Choose Cyph3rfall, then Settings.
   Click OK to save, Preview to test, and Apply to use it.
4. Set the Windows wait time. Select "On resume, display logon screen" if
   you want Windows to require sign-in. The saver never handles passwords.
   Test the idle timeout separately. Preview is not a lock.

QUICK TEST
Rain enters continuously from the top at startup. The settings editor shows rain immediately.
Double-click Cyph3rfall.scr for full screen. Press Escape or move the mouse
to exit. Right-click and choose Configure for settings. No install is needed
for those tests. First launch may take a few seconds to unpack .NET.

UPGRADE
Close Screen Saver Settings and exit the optional tray app. Run Install.cmd
as administrator and confirm replacement. Your user settings stay in place.

SETTINGS
The settings window opens centered and remembers its position on this PC,
even if you click Cancel. If the saved display is missing, it opens centered again.
Settings follow the Windows app color mode. About includes the website,
contact email and a manual GitHub update check. It does not install updates.
Clock > Let rain show through the time and date is on by default.
With preset matching on, the time uses the stream highlight (82% opacity)
and the date uses the rain color (65%).
Uncheck for solid text. The clock and date stay together in the upper third
with a slight drift. Messages use up to 30 uppercase characters, centered
two-thirds down the screen. Each rain head lights its own character.
The completed message fades together and repeats after eight seconds.
Leave the message blank to hide it.
The Rain tab controls the soft glow on stream heads and message letters.
Rain speed offers Slow (0.5x), Normal (1x) and Fast (2x). Older slider
values use the nearest choice when saved. All speeds work in Classic dense
mode. Adjusting Density exits Classic and uses your selected value. Color cycle speed appears only in Spectrafall mode.
Rain has nine presets. Chromafall changes each stream's color when it wraps.
Spectrafall cycles through eight hues starting at the selected preset. White
transitions into red. The settings preview cycles eight times faster.
The Message tab also controls whether overlays stay on the main screen.
Profiles imports and exports Mac-compatible visual JSON. The time and date prefer
Gill Sans MT, then Gill Sans Nova, Segoe UI and Arial. A saved font takes
priority when installed. If missing, its name is retained for later use.
Cancel discards pending changes. Export uses the current preview.
Settings are saved per user in %APPDATA%\Cyph3rfall\settings.json.
Back this up first if you want to keep your previous Windows configuration.

OPTIONAL TRAY
Run "%SystemRoot%\System32\Cyph3rfall.scr" /tray from Run (Win+R) for a
tray icon, hotkey and optional launch at login. The Tray tab is hidden in this build.
Existing tray settings are retained. Manual and tray launches do not lock the PC.

REMOVE
Disable Launch at Login and quit the optional tray. Select a different saver
in Windows, click Apply and close the dialog. Delete only Cyph3rfall.scr from
%SystemRoot%\System32 as administrator. Your JSON settings stay in place. No Windows services or scheduled tasks are installed.

