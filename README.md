# Cyph3rfall for Windows 1.0

Digital rain for Windows 11 x64. Cyph3rfall installs as a native Windows screen saver and appears alongside the built-in choices in **Screen Saver Settings**.

[Windows releases](https://github.com/ikaazu/Cyph3rfall-Windows/releases) | [Website](https://cyph3rfall.app/#windows) | [macOS edition](https://github.com/ikaazu/Cyph3rfall)

![Cyph3rfall for Windows in dark mode with a green rain preview](docs/windows-dark.png)

## Install

1. From **Releases**, download **Cyph3rfall-Windows-1.0-x64.zip**. Extract the entire ZIP.
2. Close Screen Saver Settings. Right-click **Install.cmd** and choose **Run as administrator**. The installer copies and verifies Cyph3rfall.scr in Windows System32.
3. Search Start for **Change screen saver**. Select **Cyph3rfall**, open **Settings**, then click **OK**. Use **Preview** to try it.
4. Choose a wait time and your preferred sign-in behavior. Click **Apply**.

The download includes the .NET runtime. No background app is required. See the [full instructions](distribution/Readme.txt) for upgrades and removal.

## Customize the rain

- Choose from nine colors, randomized Chromafall streams or the Spectrafall color cycle.
- Adjust rain speed, density, glyph size, spacing, trails and glow in the live preview.
- Show a clock and date with optional transparency, subtle movement and colors that follow the rain.
- Watch the rain reveal a message of up to 30 characters, one passing stream at a time.
- Use multiple displays, limit overlays to the primary screen and exchange visual profiles with the Mac edition.

[Light mode screenshot](docs/windows-light.png) | [Release notes](CHANGELOG.md)

## Privacy

Settings are saved in your Windows user profile. The screen saver makes no network requests. **About > Check for updates** contacts GitHub only when you click it. The site and email links open in your default apps.

## Build and test

Install the .NET 10 SDK on Windows x64. From the repository root run
`./scripts/Build-ScreenSaver.ps1` in PowerShell. This runs the tests and
creates an unsigned self-contained saver and ZIP under artifacts.
Use the current serviced SDK and runtime packs when rebuilding. The older
Publish-Windows.ps1 is for EXE packaging experiments only.

For development run `dotnet run --project src/Cyph3rfall -- /c`.

| Argument | Behavior |
| --- | --- |
| /s | Full screen on every monitor, exit on input |
| /c or /c:HWND | Modal settings with live preview |
| /p HWND | Child preview attached to the selector |
| /tray | Optional legacy tray companion |
| No arguments | Settings |

Windows controls idle activation and sign-in on resume. The companion has its
own optional timer and hotkey. 

## Clock fonts

The clock and date prefer Gill Sans MT, then Gill Sans Nova, Segoe UI and Arial.
Installed user selections take priority, including existing Segoe UI choices.
Missing font preferences survive saves and JSON round trips. Reset visuals
restores the preferred default along with the other visual defaults.
No font files are bundled.

## Rendering and profiles

RainCanvas composites the cached glyph masks into a WriteableBitmap and
uploads changed tiles. Full-screen movement uses elapsed compositor time with eight vertical
subpixel positions per pixel. Character swaps and flashes keep a fixed 60 Hz
simulation clock. Long stalls are capped at 50 ms. Actual frame rate depends
on the compositor, display refresh rate and graphics workload.
Chromafall picks a new preset on wrap. Spectrafall interpolates the Mac hue
sequence over 90, 45 or 20 seconds per transition. The clock uses Windows
regional formats. Primary-only applies to overlays while rain covers all displays.

VisualProfile maps Mac v1 JSON to Windows properties. Startup, shortcuts and
idle timeout stay local. Test existing settings with a backup before deploying.

## Validation before distribution

Check selector preview refresh after saving. Test sleep and resume, Windows
sign-in, mixed DPI displays and hot-plug on the target hardware. Run performance
checks at maximum density on 4K screens. Sign the final SCR after publishing
if distributing under a verified publisher.

Original project by Greg Stock. [Mac version](https://github.com/ikaazu/Cyph3rfall)
and [Windows repository](https://github.com/ikaazu/Cyph3rfall-Windows).
