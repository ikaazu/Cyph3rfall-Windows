# Cyph3rfall for Windows

A minimal Windows 11 port of [Cyph3rfall](https://cyph3rfall.app), the macOS ambient Matrix-rain
screensaver. C#/.NET 8, WPF, no third-party dependencies.

---

## Features (v1 — minimal port)

- Rain animation with all 9 color presets (Green, Amber, Cyan, White, Purple, Blue, Red, Orange, Pink)
- Speed, density, glyph size, trail length, column spacing, glow toggle, Classic Dense Mode
- System tray icon — Start Now, Settings, Launch at Login, Quit
- Idle activation (configurable timeout)
- Global hotkey to trigger Start Now
- Multi-monitor support, one shared render loop driving every screen
- Settings persisted as JSON in `%AppData%\Cyph3rfall\settings.json`

Not yet ported: message overlay, clock overlay, password lock, auto-update, import/export,
Chromafall, Spectrafall — same tier as the macOS app's post-v1.0 polish.

---

## Requirements

- Windows 11 (Windows 10 should work but is untested)
- .NET 8 SDK (Desktop workload) to build
- No admin rights required for normal operation

---

## Build

```
dotnet build Cyph3rfall.sln
```

Run the tests:

```
dotnet test
```

Run the app:

```
dotnet run --project src/Cyph3rfall
```

---

## Known items to verify on real hardware

This v1 scaffold was written without access to a Windows machine (developed alongside the macOS
app on macOS). The following are implemented per WPF/Win32 documentation but have **not** been
build-verified or run-verified:

- **Multi-monitor DPI mapping** — `RainSessionService` maps `System.Windows.Forms.Screen.Bounds`
  (device pixels) directly onto WPF `Window.Left/Top/Width/Height` (DIPs). This is correct on
  uniform-DPI setups. `ApplicationHighDpiMode=PerMonitorV2` in the `.csproj` declares Per-Monitor
  V2 DPI awareness, but window placement on mixed-DPI multi-monitor rigs should be checked and
  adjusted if misaligned.
- **Glow rendering** — a cheap halo (three stacked bitmap blits at increasing scale/decreasing
  opacity) stands in for a true blur, since WPF's `Effect`/`DropShadowEffect` doesn't scale to
  hundreds of live glyphs at 60fps. Visual tuning of the halo scale/opacity constants in
  `RainCanvas.DrawGlowGlyph` may be worth revisiting once it's actually on screen.
- **Hotkey capture UX** — `SettingsWindow`'s "Record…" button captures the next non-modifier
  keypress via `PreviewKeyDown`. Untested against edge cases like `PrintScreen` or IME input.
- **General visual parity** — glyph pool weighting, column density math, and fade timings are
  ported 1:1 from the macOS app's Swift source, but font metrics differ between AppKit and WPF
  (`Consolas` here vs. `.monospacedSystemFont` on Mac), so exact spacing/proportions will need a
  side-by-side comparison pass.

---

## Architecture notes

- `Rendering/GlyphAtlas.cs` pre-renders each (character, color) pair into a `RenderTargetBitmap`
  once and blits it every frame — mirrors the macOS app's `GlyphAtlas.swift` (CGImage-based).
- `Services/RainSessionService.cs` drives every monitor's `RainCanvas` from a single
  `CompositionTarget.Rendering` subscription — mirrors the macOS app's shared `CVDisplayLink`
  (one display link ticking every view, not one per screen).
- `NativeMethods.cs` holds every Win32 P/Invoke declaration in one place, matching the sibling
  [SaverSwitch](../SaverSwitch) project's convention.
