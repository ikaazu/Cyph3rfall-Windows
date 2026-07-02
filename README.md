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

Confirmed working: build is clean, all unit tests pass, and rain renders smoothly with no
crashes, verified both in a Windows 11 VM (Parallels on Apple Silicon) and on real hardware
(Ryzen 7 5800X + RTX 3080, 4K). Three distinct performance issues were found and fixed along the
way — see `Rendering/RainCanvas.cs` and the git history for detail on each:

1. **Per-glyph GPU draw calls** — the original approach drew every glyph as its own
   `DrawingContext.DrawImage` call. With hundreds of columns and dozens of trail glyphs each,
   that's thousands of individual draw submissions per frame — fine on real hardware, but pegged
   a virtualized display adapter (Parallels) at 100% GPU with the CPU idle. Fixed by compositing
   the whole frame into one `WriteableBitmap` on the CPU and issuing a single `DrawImage` per
   frame regardless of column count.
2. **Per-pixel floating-point blend cost** — even after (1), the CPU-side blend loop used
   `double` math and `Math.Clamp` per pixel; at 4K with a few thousand glyph blends per frame this
   was a measurable cost on real hardware. Replaced with integer fixed-point blending (see the
   `BlendGlyph` doc comment for the bounds proof that makes clamping unnecessary).
3. **Whole-frame GPU texture upload every frame** — `WriteableBitmap.AddDirtyRect` was called on
   the entire frame buffer every frame regardless of how little changed, forcing a ~33MB re-upload
   at 4K on every frame, independent of density (confirmed: this didn't improve even at 10%
   density, and showed as GPU load rather than CPU). Fixed by tracking the union of this frame's
   and the previous frame's touched region and only clearing/uploading that.

Also identified, not a code bug: enabling **HDR** on the display caused a distinct flickering
artifact on top of the above — Windows' compositor does extra tone-mapping for SDR content (this
app doesn't render anything HDR-aware) on an HDR-enabled desktop, and that's compositor-level
overhead outside the app's control. Disabling HDR eliminated it entirely.

After all of the above, a small amount of residual frame-time jitter remains on 4K real hardware —
judged minor enough not to be worth further chasing for v1; likely just normal frame-pacing
variance for a continuous animation on a general-purpose (non-realtime) OS.

Still unverified:

- **Multi-monitor DPI mapping** — `RainSessionService` maps `System.Windows.Forms.Screen.Bounds`
  (device pixels) directly onto WPF `Window.Left/Top/Width/Height` (DIPs). This is correct on
  uniform-DPI setups. `ApplicationHighDpiMode=PerMonitorV2` in the `.csproj` declares Per-Monitor
  V2 DPI awareness, but window placement on mixed-DPI multi-monitor rigs should be checked and
  adjusted if misaligned.
- **Glow rendering** — simplified to a same-size white underlay at partial opacity behind the head
  glyph, not a true blur (the earlier scaled halo approach was dropped along with the per-glyph
  GPU draw calls fixed above). Worth a visual pass to see if it reads as "glow" convincingly
  enough, or needs more presence.
- **Hotkey capture UX** — `SettingsWindow`'s "Record…" button captures the next non-modifier
  keypress via `PreviewKeyDown`. Untested against edge cases like `PrintScreen` or IME input.
- **General visual parity** — glyph pool weighting, column density math, and fade timings are
  ported 1:1 from the macOS app's Swift source, but font metrics differ between AppKit and WPF
  (`Consolas` here vs. `.monospacedSystemFont` on Mac), so exact spacing/proportions will need a
  side-by-side comparison pass.
- **Real multi-monitor** — verified on one display (VM and real hardware); not yet tested with
  more than one screen attached.

---

## Architecture notes

- `Rendering/GlyphAtlas.cs` pre-renders each (character, color) pair once into raw
  premultiplied-BGRA32 pixel bytes and caches them — mirrors the macOS app's `GlyphAtlas.swift`
  (CGImage-based) in intent, but caches raw pixels instead of GPU-backed bitmaps.
- `Rendering/RainCanvas.cs` composites a frame into one `WriteableBitmap` via manual unsafe
  pointer blending in integer fixed-point (premultiplied-alpha "over" compositing), then issues a
  single `DrawingContext.DrawImage` call per frame. `ComposeFrame` runs a cheap bounds-only pass
  first to find the union of this frame's and the previous frame's touched region, and only
  clears/redraws/marks-dirty that region rather than the whole canvas — see the "Known items"
  section above for why (whole-frame `AddDirtyRect` forces a full GPU texture re-upload every
  frame regardless of how little changed).
- `Services/RainSessionService.cs` drives every monitor's `RainCanvas` from a single
  `CompositionTarget.Rendering` subscription — mirrors the macOS app's shared `CVDisplayLink`
  (one display link ticking every view, not one per screen).
- `NativeMethods.cs` holds every Win32 P/Invoke declaration in one place, matching the sibling
  [SaverSwitch](../SaverSwitch) project's convention.
