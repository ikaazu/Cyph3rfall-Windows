using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cyph3rfall.Models;
// UseWPF + UseWindowsForms together pull in System.Drawing's implicit global
// usings alongside WPF's, making these names ambiguous — alias them explicitly.
using Color = System.Windows.Media.Color;
using Size = System.Windows.Size;

namespace Cyph3rfall.Rendering;

/// <summary>
/// Renders the Matrix rain animation. Ported from the macOS app's
/// Cyph3rfallView.swift, adapted to WPF.
///
/// Composites the entire frame into one WriteableBitmap on the CPU, then
/// hands the GPU a single DrawImage call per frame. An earlier version drew
/// every glyph as its own DrawingContext.DrawImage call — correct, but with
/// hundreds of columns and dozens of trail glyphs each, that's thousands of
/// individual GPU draw submissions per frame, which overwhelmed a
/// virtualized display adapter (100% GPU, idle CPU) even though real
/// hardware absorbs it fine.
///
/// Only the region that actually changed (this frame's glyphs, unioned with
/// the previous frame's, since that's what needs erasing back to black) is
/// cleared and marked dirty via WriteableBitmap.AddDirtyRect — marking the
/// entire frame dirty every frame forces WPF to re-upload the whole bitmap
/// as a GPU texture regardless of how little of it changed, which shows up
/// as GPU/bandwidth pressure independent of how many glyphs are on screen
/// (confirmed: lowering density did not reduce it before this fix).
///
/// Driven externally: the owning RainSessionService calls Tick(dt) every
/// frame to advance physics, then InvalidateVisual() on a gated schedule to
/// trigger an actual redraw — mirrors the Mac app's shared CVDisplayLink
/// tick-vs-redraw split.
/// </summary>
public sealed class RainCanvas : FrameworkElement
{
    private Cyph3rfallSettings _settings = Cyph3rfallSettings.Default;
    public Cyph3rfallSettings Settings
    {
        get => _settings;
        set
        {
            _settings = value;
            Rebuild();
        }
    }

    private readonly GlyphAtlas _atlas = new();
    private readonly List<GlyphColumn> _columns = new();
    private double _columnStep;

    private WriteableBitmap? _frameBuffer;
    private int _pixelWidth;
    private int _pixelHeight;

    // Dirty-region tracking across frames — see class doc.
    private bool _forceFullClear = true;
    private bool _prevHadContent;
    private int _prevMinX, _prevMinY, _prevMaxX, _prevMaxY;

    private static readonly Typeface MonoTypeface = new("Consolas");

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Rebuild();
    }

    /// <summary>Advances physics for one frame. Does not trigger a redraw.</summary>
    public void Tick(double dt)
    {
        foreach (var col in _columns)
        {
            col.Update(dt);
            if (col.IsOffScreen)
                col.Reset(_settings);
        }
    }

    private void Rebuild()
    {
        var size = new Size(ActualWidth, ActualHeight);
        if (size.Width <= 0 || size.Height <= 0) return;

        double cell = _settings.GlyphSize;
        double spacingMultiplier = _settings.ColumnSpacingIndex == 0 ? 1.00 : 0.75;
        double colStep = Math.Ceiling(cell * spacingMultiplier);
        _columnStep = colStep;

        _atlas.Configure(cell, MonoTypeface, cell * 0.85);
        _atlas.Invalidate();
        _atlas.PrewarmPreset(_settings.ColorPreset, MatrixGlyphPool.Glyphs);

        // Classic Dense Mode overrides density, trail length, and minimum speed.
        double effectiveDensity = _settings.ClassicDenseMode ? 1.0 : Math.Max(0.01, _settings.Density);
        int effectiveTrailLength = _settings.ClassicDenseMode
            ? Math.Min(_settings.TrailLength, 12)
            : _settings.TrailLength;
        double effectiveSpeed = _settings.ClassicDenseMode
            ? Math.Max(_settings.SpeedMultiplier, 1.5)
            : _settings.SpeedMultiplier;

        var effectiveSettings = _settings with
        {
            Density = effectiveDensity,
            TrailLength = effectiveTrailLength,
            SpeedMultiplier = effectiveSpeed,
        };

        // Density 0..1 = probability a slot gets one stream.
        // Density >1 = every slot gets floor(density) streams, plus the
        // fractional remainder as the probability of one extra.
        int totalSlots = Math.Max(1, (int)(size.Width / colStep));
        int guaranteed = (int)effectiveDensity;
        double extraProb = effectiveDensity - guaranteed;

        double columnOffset = (size.Width - totalSlots * colStep) / 2.0;

        _columns.Clear();
        var rnd = System.Random.Shared;
        for (int i = 0; i < totalSlots; i++)
        {
            double x = columnOffset + i * colStep;
            for (int s = 0; s < guaranteed; s++)
                _columns.Add(new GlyphColumn(i, x, size.Height, cell, effectiveSettings));
            if (rnd.NextDouble() < extraProb)
                _columns.Add(new GlyphColumn(i, x, size.Height, cell, effectiveSettings));
        }

        // Layout/settings just changed wholesale — the next composited frame
        // can't rely on last frame's tracked region, so force one full clear.
        _forceFullClear = true;
        InvalidateVisual();
    }

    private void EnsureFrameBuffer()
    {
        int w = Math.Max(1, (int)Math.Ceiling(ActualWidth));
        int h = Math.Max(1, (int)Math.Ceiling(ActualHeight));
        if (_frameBuffer is not null && _pixelWidth == w && _pixelHeight == h) return;

        _pixelWidth = w;
        _pixelHeight = h;
        _frameBuffer = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
        _forceFullClear = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        EnsureFrameBuffer();
        if (_frameBuffer is null) return;

        ComposeFrame(_frameBuffer);
        dc.DrawImage(_frameBuffer, new Rect(0, 0, ActualWidth, ActualHeight));
    }

    private unsafe void ComposeFrame(WriteableBitmap frame)
    {
        frame.Lock();
        try
        {
            byte* basePtr = (byte*)frame.BackBuffer;
            int stride = frame.BackBufferStride;

            double cell = _settings.GlyphSize;
            int fgColorId = (int)_settings.ColorPreset * 2;
            int headColorId = (int)_settings.ColorPreset * 2 + 1;
            Color fg = ColorPresetPalette.Foreground(_settings.ColorPreset);
            Color head = ColorPresetPalette.Head(_settings.ColorPreset);

            // Pass 1 — bounds only (cheap: no pixel writes, no atlas lookups)
            // so we know how big a region actually needs clearing/redrawing
            // before touching any pixels.
            int curMinX = int.MaxValue, curMinY = int.MaxValue;
            int curMaxX = int.MinValue, curMaxY = int.MinValue;
            foreach (var col in _columns)
                DrawColumn(basePtr, stride, col, cell, fgColorId, headColorId, fg, head,
                    blend: false, ref curMinX, ref curMinY, ref curMaxX, ref curMaxY);

            bool curHasContent = curMinX < curMaxX && curMinY < curMaxY;

            int clearMinX, clearMinY, clearMaxX, clearMaxY;
            if (_forceFullClear || !_prevHadContent)
            {
                clearMinX = 0; clearMinY = 0; clearMaxX = _pixelWidth; clearMaxY = _pixelHeight;
            }
            else if (!curHasContent)
            {
                clearMinX = _prevMinX; clearMinY = _prevMinY; clearMaxX = _prevMaxX; clearMaxY = _prevMaxY;
            }
            else
            {
                clearMinX = Math.Min(_prevMinX, curMinX);
                clearMinY = Math.Min(_prevMinY, curMinY);
                clearMaxX = Math.Max(_prevMaxX, curMaxX);
                clearMaxY = Math.Max(_prevMaxY, curMaxY);
            }

            bool haveClearRegion = clearMinX < clearMaxX && clearMinY < clearMaxY;
            if (haveClearRegion)
                ClearRegionToOpaqueBlack(basePtr, stride, clearMinX, clearMinY, clearMaxX, clearMaxY);

            // Pass 2 — actually blend. Bounds accumulators are unused here.
            int dummyA = 0, dummyB = 0, dummyC = 0, dummyD = 0;
            foreach (var col in _columns)
                DrawColumn(basePtr, stride, col, cell, fgColorId, headColorId, fg, head,
                    blend: true, ref dummyA, ref dummyB, ref dummyC, ref dummyD);

            if (haveClearRegion)
            {
                frame.AddDirtyRect(new Int32Rect(
                    clearMinX, clearMinY, clearMaxX - clearMinX, clearMaxY - clearMinY));
            }

            _prevMinX = curMinX; _prevMinY = curMinY; _prevMaxX = curMaxX; _prevMaxY = curMaxY;
            _prevHadContent = curHasContent;
            _forceFullClear = false;
        }
        finally
        {
            frame.Unlock();
        }
    }

    private static unsafe void ClearRegionToOpaqueBlack(byte* basePtr, int stride,
        int minX, int minY, int maxX, int maxY)
    {
        // Pbgra32, B=G=R=0, A=255 — as a little-endian uint that's 0xFF000000.
        int rowWidth = maxX - minX;
        for (int y = minY; y < maxY; y++)
        {
            uint* row = (uint*)(basePtr + y * stride) + minX;
            for (int x = 0; x < rowWidth; x++)
                row[x] = 0xFF000000;
        }
    }

    /// <summary>
    /// Iterates every visible glyph in the column. When blend is false, only
    /// expands the (minX,minY)-(maxX,maxY) bounds that WOULD be touched — no
    /// pixel writes, no atlas lookups. When true, actually composites. Both
    /// passes share the same geometry/clipping logic so they can't drift out
    /// of sync with each other.
    /// </summary>
    private unsafe void DrawColumn(byte* frameBase, int frameStride, GlyphColumn col, double cell,
        int fgColorId, int headColorId, Color fg, Color head, bool blend,
        ref int minX, ref int minY, ref int maxX, ref int maxY)
    {
        double viewH = ActualHeight;
        // TrailLength, not Glyphs.Length — the array's capacity can exceed
        // the logical trail length (see GlyphColumn.Reset).
        int count = col.TrailLength;
        int cellPx = _atlas.CellPixelSize;

        for (int i = 0; i < count; i++)
        {
            double glyphTop = col.HeadY - i * cell;
            if (glyphTop + cell <= 0 || glyphTop >= viewH) continue;

            int destX = (int)Math.Round(col.X);
            int destY = (int)Math.Round(glyphTop);

            if (i == 0)
            {
                // Head glyph — always full opacity. Glow is a same-size white
                // underlay at partial opacity rather than a scaled/blurred
                // halo — scaling would need resampling in the manual blend
                // path below, which isn't worth the risk for this pass.
                bool flash = col.FlashTimer > 0;
                int colorId = flash ? GlyphAtlas.WhiteId : headColorId;
                Color color = flash ? Colors.White : head;

                if (_settings.ShowGlow)
                {
                    byte[]? whitePixels = blend
                        ? _atlas.PixelsFor(col.Glyphs[0], GlyphAtlas.WhiteId, Colors.White)
                        : null;
                    Touch(frameBase, frameStride, blend, whitePixels, cellPx, destX, destY, 0.35,
                        ref minX, ref minY, ref maxX, ref maxY);
                }

                byte[]? pixels = blend ? _atlas.PixelsFor(col.Glyphs[0], colorId, color) : null;
                Touch(frameBase, frameStride, blend, pixels, cellPx, destX, destY, 1.0,
                    ref minX, ref minY, ref maxX, ref maxY);
            }
            else
            {
                double baseAlpha = Math.Max(0, Math.Pow(1.0 - (double)i / count, 2));
                double jitter = i < col.BrightnessJitter.Length ? col.BrightnessJitter[i] : 1.0;
                double alpha = Math.Min(1.0, baseAlpha * jitter * col.ColumnBrightness);
                if (alpha <= 0.003) continue;

                byte[]? pixels = blend ? _atlas.PixelsFor(col.Glyphs[i], fgColorId, fg) : null;
                Touch(frameBase, frameStride, blend, pixels, cellPx, destX, destY, alpha,
                    ref minX, ref minY, ref maxX, ref maxY);
            }
        }
    }

    private unsafe void Touch(byte* frameBase, int frameStride, bool blend, byte[]? glyphPixels,
        int glyphSize, int destX, int destY, double alpha,
        ref int minX, ref int minY, ref int maxX, ref int maxY)
    {
        int clippedMinX = Math.Max(0, destX);
        int clippedMinY = Math.Max(0, destY);
        int clippedMaxX = Math.Min(_pixelWidth, destX + glyphSize);
        int clippedMaxY = Math.Min(_pixelHeight, destY + glyphSize);
        if (clippedMinX >= clippedMaxX || clippedMinY >= clippedMaxY) return;

        if (clippedMinX < minX) minX = clippedMinX;
        if (clippedMinY < minY) minY = clippedMinY;
        if (clippedMaxX > maxX) maxX = clippedMaxX;
        if (clippedMaxY > maxY) maxY = clippedMaxY;

        if (blend && glyphPixels is not null)
            BlendGlyph(frameBase, frameStride, _pixelWidth, _pixelHeight, glyphPixels, glyphSize, destX, destY, alpha);
    }

    /// <summary>
    /// Alpha-blends a cached premultiplied-BGRA32 glyph (glyphSize x glyphSize)
    /// into the frame buffer at (destX, destY), clipped to the frame buffer's
    /// bounds, with an extra uniform opacity multiplier applied on top of each
    /// pixel's own alpha. Standard "over" compositing for premultiplied alpha,
    /// done in integer fixed-point (0-255 scale) rather than per-pixel double
    /// math — at 4K with a few thousand glyphs per frame the floating-point
    /// version was a measurable cost even after the GPU-draw-call fix.
    ///
    /// No clamping is needed: since premultiplied alpha guarantees each color
    /// byte is never greater than the pixel's own alpha byte (srcRow[c] &lt;= srcA),
    /// it follows that sB &lt;= srcA*scaledAlpha/255 = effA, and dstRow[c] &lt;= 255
    /// so dstRow[c]*invA/255 &lt;= invA — meaning sB + dstRow[c]*invA/255 is always
    /// &lt;= effA + invA == 255 exactly.
    /// </summary>
    private static unsafe void BlendGlyph(byte* frameBase, int frameStride, int frameWidth, int frameHeight,
        byte[] glyphPixels, int glyphSize, int destX, int destY, double alpha)
    {
        if (alpha <= 0.003 || glyphSize <= 0) return;

        int srcStartX = 0, srcStartY = 0;
        int dstStartX = destX, dstStartY = destY;
        int width = glyphSize, height = glyphSize;

        if (dstStartX < 0) { srcStartX = -dstStartX; width += dstStartX; dstStartX = 0; }
        if (dstStartY < 0) { srcStartY = -dstStartY; height += dstStartY; dstStartY = 0; }
        if (dstStartX + width > frameWidth) width = frameWidth - dstStartX;
        if (dstStartY + height > frameHeight) height = frameHeight - dstStartY;
        if (width <= 0 || height <= 0) return;

        int glyphStride = glyphSize * 4;
        int scaledAlpha = Math.Clamp((int)(alpha * 255.0 + 0.5), 0, 255);

        fixed (byte* glyphBaseFixed = glyphPixels)
        {
            byte* glyphBase = glyphBaseFixed;
            for (int row = 0; row < height; row++)
            {
                byte* srcRow = glyphBase + (srcStartY + row) * glyphStride + srcStartX * 4;
                byte* dstRow = frameBase + (dstStartY + row) * frameStride + dstStartX * 4;

                for (int col = 0; col < width; col++)
                {
                    int srcA = srcRow[3];
                    if (srcA != 0)
                    {
                        int effA = (srcA * scaledAlpha) / 255;
                        int invA = 255 - effA;

                        int sB = (srcRow[0] * scaledAlpha) / 255;
                        int sG = (srcRow[1] * scaledAlpha) / 255;
                        int sR = (srcRow[2] * scaledAlpha) / 255;

                        dstRow[0] = (byte)(sB + (dstRow[0] * invA) / 255);
                        dstRow[1] = (byte)(sG + (dstRow[1] * invA) / 255);
                        dstRow[2] = (byte)(sR + (dstRow[2] * invA) / 255);
                        // dstRow[3] stays 255 — the frame buffer is always opaque.
                    }

                    srcRow += 4;
                    dstRow += 4;
                }
            }
        }
    }
}
