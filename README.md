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

Confirmed working via `dotnet build` / `dotnet test` / `dotnet run` in a Windows 11 VM (Parallels
on Apple Silicon): build is clean, all unit tests pass, the app runs, and rain renders at full
frame rate with no crashes. An earlier version drew every glyph as its own GPU draw call and was
unusably slow (~1fps) under Parallels' virtualized display adapter (100% GPU, 7% CPU) — fixed by
compositing each frame into one `WriteableBitmap` on the CPU and issuing a single `DrawImage` per
frame regardless of column count (see `Rendering/RainCanvas.cs`).

Still unverified — not yet tested on real (non-virtualized) hardware or multi-monitor:

- **Multi-monitor DPI mapping** — `RainSessionService` maps `System.Windows.Forms.Screen.Bounds`
  (device pixels) directly onto WPF `Window.Left/Top/Width/Height` (DIPs). This is correct on
  uniform-DPI setups. `ApplicationHighDpiMode=PerMonitorV2` in the `.csproj` declares Per-Monitor
  V2 DPI awareness, but window placement on mixed-DPI multi-monitor rigs should be checked and
  adjusted if misaligned.
- **Glow rendering** — simplified to a same-size white underlay at partial opacity behind the head
  glyph, not a true blur (the earlier scaled halo approach was dropped along with the per-glyph
  GPU draw calls that caused the slowness above). Worth a visual pass to see if it reads as
  "glow" convincingly enough, or needs more presence.
- **Hotkey capture UX** — `SettingsWindow`'s "Record…" button captures the next non-modifier
  keypress via `PreviewKeyDown`. Untested against edge cases like `PrintScreen` or IME input.
- **General visual parity** — glyph pool weighting, column density math, and fade timings are
  ported 1:1 from the macOS app's Swift source, but font metrics differ between AppKit and WPF
  (`Consolas` here vs. `.monospacedSystemFont` on Mac), so exact spacing/proportions will need a
  side-by-side comparison pass.
- **Real (non-VM) hardware and real multi-monitor** — everything so far has been tested on one
  virtual display in a VM.

---

## Architecture notes

- `Rendering/GlyphAtlas.cs` pre-renders each (character, color) pair once into raw
  premultiplied-BGRA32 pixel bytes and caches them — mirrors the macOS app's `GlyphAtlas.swift`
  (CGImage-based) in intent, but caches raw pixels instead of GPU-backed bitmaps.
- `Rendering/RainCanvas.cs` composites an entire frame into one `WriteableBitmap` via manual
  unsafe pointer blending (premultiplied-alpha "over" compositing), then issues a single
  `DrawingContext.DrawImage` call per frame. Drawing each glyph as its own GPU draw call was the
  original approach and is correct on real hardware, but overwhelmed a virtualized display
  adapter — see the "Known items" section above.
- `Services/RainSessionService.cs` drives every monitor's `RainCanvas` from a single
  `CompositionTarget.Rendering` subscription — mirrors the macOS app's shared `CVDisplayLink`
  (one display link ticking every view, not one per screen).
- `NativeMethods.cs` holds every Win32 P/Invoke declaration in one place, matching the sibling
  [SaverSwitch](../SaverSwitch) project's convention.
