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
/// Changed areas are tracked in tiles for the current and previous frames,
/// coalesced into upload rectangles, then cleared and marked dirty through
/// WriteableBitmap.AddDirtyRect. Dense scenes fall back to one full-frame
/// update when many small uploads would cost more.
///
/// Driven externally: RainSessionService advances physics and redraws at a
/// fixed 60 Hz regardless of the monitor compositor's callback rate.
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
    private DpiScale _dpi = new(1.0, 1.0);

    // Tiled dirty-region tracking across frames — see class doc.
    private bool _forceFullClear = true;
    private DirtyTileMap? _currentDirtyTiles;
    private DirtyTileMap? _previousDirtyTiles;
    private readonly List<Int32Rect> _dirtyRectangles = new();

    private static readonly Typeface MonoTypeface = new("Consolas");

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Rebuild();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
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
        if (ActualWidth <= 0 || ActualHeight <= 0) return;

        _dpi = VisualTreeHelper.GetDpi(this);
        var pixelSize = RenderPixelSize.FromDips(
            ActualWidth, ActualHeight, _dpi.DpiScaleX, _dpi.DpiScaleY);
        var size = new Size(pixelSize.Width, pixelSize.Height);

        double cell = _settings.GlyphSize * _dpi.DpiScaleY;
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
            SpeedMultiplier = effectiveSpeed * _dpi.DpiScaleY,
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
        _dpi = VisualTreeHelper.GetDpi(this);
        var size = RenderPixelSize.FromDips(
            ActualWidth, ActualHeight, _dpi.DpiScaleX, _dpi.DpiScaleY);
        int w = size.Width;
        int h = size.Height;
        if (_frameBuffer is not null && _pixelWidth == w && _pixelHeight == h) return;

        _pixelWidth = w;
        _pixelHeight = h;
        _frameBuffer = new WriteableBitmap(
            w,
            h,
            _dpi.PixelsPerInchX,
            _dpi.PixelsPerInchY,
            PixelFormats.Pbgra32,
            null);
        _currentDirtyTiles = new DirtyTileMap(w, h);
        _previousDirtyTiles = new DirtyTileMap(w, h);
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

            double cell = _settings.GlyphSize * _dpi.DpiScaleY;
            int fgColorId = (int)_settings.ColorPreset * 2;
            int headColorId = (int)_settings.ColorPreset * 2 + 1;
            Color fg = ColorPresetPalette.Foreground(_settings.ColorPreset);
            Color head = ColorPresetPalette.Head(_settings.ColorPreset);

            if (_currentDirtyTiles is null || _previousDirtyTiles is null) return;

            // Pass 1 — mark tiles occupied by the current frame. The union of
            // current and previous tiles covers both drawing and erasure.
            _currentDirtyTiles.Clear();
            foreach (var col in _columns)
                DrawColumn(basePtr, stride, col, cell, fgColorId, headColorId, fg, head,
                    blend: false, _currentDirtyTiles);

            _dirtyRectangles.Clear();
            if (_forceFullClear)
                _dirtyRectangles.Add(new Int32Rect(0, 0, _pixelWidth, _pixelHeight));
            else
                _currentDirtyTiles.WriteUnionRectangles(_previousDirtyTiles, _dirtyRectangles);

            // Many tile uploads cost more than one contiguous upload once most
            // of the frame is dirty, so dense scenes deliberately fall back.
            long dirtyArea = 0;
            foreach (var rectangle in _dirtyRectangles)
                dirtyArea += (long)rectangle.Width * rectangle.Height;
            long frameArea = (long)_pixelWidth * _pixelHeight;
            if (_dirtyRectangles.Count > 128 || dirtyArea * 10 >= frameArea * 7)
            {
                _dirtyRectangles.Clear();
                _dirtyRectangles.Add(new Int32Rect(0, 0, _pixelWidth, _pixelHeight));
            }

            foreach (var rectangle in _dirtyRectangles)
                ClearRegionToOpaqueBlack(basePtr, stride, rectangle);

            // Pass 2 — actually blend. Bounds accumulators are unused here.
            foreach (var col in _columns)
                DrawColumn(basePtr, stride, col, cell, fgColorId, headColorId, fg, head,
                    blend: true, dirtyTiles: null);

            foreach (var rectangle in _dirtyRectangles)
                frame.AddDirtyRect(rectangle);

            (_currentDirtyTiles, _previousDirtyTiles) = (_previousDirtyTiles, _currentDirtyTiles);
            _forceFullClear = false;
        }
        finally
        {
            frame.Unlock();
        }
    }

    private static unsafe void ClearRegionToOpaqueBlack(byte* basePtr, int stride, Int32Rect rectangle)
    {
        // Pbgra32, B=G=R=0, A=255 — as a little-endian uint that's 0xFF000000.
        for (int y = rectangle.Y; y < rectangle.Y + rectangle.Height; y++)
        {
            uint* row = (uint*)(basePtr + y * stride) + rectangle.X;
            for (int x = 0; x < rectangle.Width; x++)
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
        DirtyTileMap? dirtyTiles)
    {
        double viewH = _pixelHeight;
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
                    GlyphRaster? whiteRaster = blend
                        ? _atlas.RasterFor(col.Glyphs[0], GlyphAtlas.WhiteId, Colors.White)
                        : null;
                    Touch(frameBase, frameStride, blend, whiteRaster, cellPx, destX, destY, 89,
                        dirtyTiles);
                }

                GlyphRaster? raster = blend ? _atlas.RasterFor(col.Glyphs[0], colorId, color) : null;
                Touch(frameBase, frameStride, blend, raster, cellPx, destX, destY, 255,
                    dirtyTiles);
            }
            else
            {
                byte opacity = col.TrailOpacities[i];
                if (opacity == 0) continue;

                GlyphRaster? raster = blend ? _atlas.RasterFor(col.Glyphs[i], fgColorId, fg) : null;
                Touch(frameBase, frameStride, blend, raster, cellPx, destX, destY, opacity,
                    dirtyTiles);
            }
        }
    }

    private unsafe void Touch(byte* frameBase, int frameStride, bool blend, GlyphRaster? glyphRaster,
        int glyphSize, int destX, int destY, byte opacity,
        DirtyTileMap? dirtyTiles)
    {
        int clippedMinX = Math.Max(0, destX);
        int clippedMinY = Math.Max(0, destY);
        int clippedMaxX = Math.Min(_pixelWidth, destX + glyphSize);
        int clippedMaxY = Math.Min(_pixelHeight, destY + glyphSize);
        if (clippedMinX >= clippedMaxX || clippedMinY >= clippedMaxY) return;

        dirtyTiles?.Mark(new Int32Rect(
            clippedMinX,
            clippedMinY,
            clippedMaxX - clippedMinX,
            clippedMaxY - clippedMinY));

        if (blend && glyphRaster is not null)
            BlendGlyph(frameBase, frameStride, _pixelWidth, _pixelHeight, glyphRaster, destX, destY, opacity);
    }

    /// <summary>
    /// Alpha-blends the visible runs of a cached premultiplied-BGRA32 glyph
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
        GlyphRaster glyph, int destX, int destY, byte scaledAlpha)
    {
        if (scaledAlpha == 0 || glyph.Runs.Length == 0) return;

        fixed (byte* glyphBase = glyph.Pixels)
        {
            foreach (var run in glyph.Runs)
            {
                int targetY = destY + run.Y;
                if ((uint)targetY >= (uint)frameHeight) continue;

                int sourceSkip = 0;
                int targetX = destX + run.X;
                int length = run.Length;
                if (targetX < 0)
                {
                    sourceSkip = -targetX;
                    length -= sourceSkip;
                    targetX = 0;
                }
                if (targetX + length > frameWidth)
                    length = frameWidth - targetX;
                if (length <= 0) continue;

                byte* srcRow = glyphBase + run.PixelOffset + sourceSkip * 4;
                byte* dstRow = frameBase + targetY * frameStride + targetX * 4;

                for (int col = 0; col < length; col++)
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
