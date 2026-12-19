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
/// variable display cadence while character effects retain their 60 Hz timing.
/// </summary>
public sealed partial class RainCanvas : FrameworkElement
{
    private Cyph3rfallSettings _settings = Cyph3rfallSettings.Default;
    public Cyph3rfallSettings Settings
    {
        get => _settings;
        set
        {
            var previous = _settings;
            _settings = value.Normalize();
            if (previous.MessageEnabled == _settings.MessageEnabled &&
                (!_settings.MessageEnabled || (previous.Message == _settings.Message &&
                    previous.PrimaryDisplayOnly == _settings.PrimaryDisplayOnly)) &&
                previous.GlyphSize == _settings.GlyphSize && previous.TrailLength == _settings.TrailLength &&
                previous.Density == _settings.Density &&
                previous.ClassicDenseMode == _settings.ClassicDenseMode && previous.ColumnSpacingIndex == _settings.ColumnSpacingIndex)
            {
                // Keep the visible streams and message in place when speed changes.
                if (previous.SpeedMultiplier != _settings.SpeedMultiplier)
                {
                    double ratio = _settings.SpeedMultiplier / previous.SpeedMultiplier;
                    foreach (var column in _columns) column.ScaleSpeed(ratio);
                    _effective = _effective with { SpeedMultiplier = _settings.SpeedMultiplier * _dpi.DpiScaleY };
                }
                return;
            }
            Rebuild();
        }
    }

    internal RainMessage? MessageRow { get; private set; }
    private double _cellPixels;
    private readonly GlyphAtlas _atlas = new();
    internal IReadOnlyList<GlyphColumn> Columns => _columns;
    private readonly List<GlyphColumn> _columns = new();
    private Cyph3rfallSettings _effective = new();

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
    private double _previewEffects;
    public void Tick(double dt)
    {
        _previewEffects += dt * 60;
        int steps = (int)_previewEffects;
        _previewEffects -= steps;
        Tick(dt, Math.Min(3, steps));
    }

    internal void Tick(double dt, int effectSteps)
    {
        _time += dt;
        MessageRow?.Advance(dt);
        foreach (var col in _columns)
        {
            double before = col.HeadY;
            col.Update(dt, effectSteps);
            MessageRow?.Cross(col.ColumnIndex, before, col.HeadY);
            if (col.IsOffScreen)
                col.Reset(_effective);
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
        string phrase = _settings.MessageEnabled && (IsPrimary || !_settings.PrimaryDisplayOnly)
            ? _settings.Message.Trim() : "";
        int count = System.Globalization.StringInfo.ParseCombiningCharacters(phrase).Length;
        // Fit small preview surfaces by shrinking the entire grid together.
        if (count > 0) cell = Math.Min(cell, Math.Max(1, Math.Floor(size.Width / count)) / spacingMultiplier);
        _cellPixels = cell;
        double colStep = Math.Ceiling(cell * spacingMultiplier);


        _atlas.Configure(cell, MonoTypeface, cell * 0.85);
        _atlas.ConfigureGlow((int)Math.Ceiling(10 * _dpi.DpiScaleY));
        // Populate before motion begins so a rare character never incurs
        // a synchronous text rasterization in the middle of a frame.
        foreach (char glyph in MatrixGlyphPool.Glyphs)
        {
            _atlas.Mask(glyph, 0);
            if (_settings.ShowGlow) _atlas.Halo(glyph, 0);
        }


        // Classic changes the stream layout only.
        double effectiveDensity = _settings.ClassicDenseMode ? 1.0 : Math.Max(0.01, _settings.Density);
        int effectiveTrailLength = _settings.ClassicDenseMode
            ? Math.Min(_settings.TrailLength, 12)
            : _settings.TrailLength;

        var effectiveSettings = _effective = _settings with
        {
            Density = effectiveDensity,
            TrailLength = effectiveTrailLength,
            SpeedMultiplier = _settings.SpeedMultiplier * _dpi.DpiScaleY,
        };

        // Density 0..1 = probability a slot gets one stream.
        // Density >1 = every slot gets floor(density) streams, plus the
        // fractional remainder as the probability of one extra.
        int totalSlots = Math.Max(1, (int)(size.Width / colStep));
        // Equal margins on either side of the message, even for odd lengths.
        if (count > 0 && totalSlots > count && (totalSlots - count) % 2 != 0) totalSlots--;
        MessageRow = count == 0 ? null : new RainMessage(phrase, totalSlots, size.Height, cell);
        int guaranteed = (int)effectiveDensity;
        double extraProb = effectiveDensity - guaranteed;

        double columnOffset = (size.Width - totalSlots * colStep) / 2.0;

        if (MessageRow != null)
            columnOffset += PrepareMessage(MessageRow, columnOffset, colStep, cell);
        else
        {
            _letters = [];
            _letterHalos = [];
        }

        _columns.Clear();
        var rnd = System.Random.Shared;
        int padding = _settings.ShowGlow ? _atlas.GlowRadius : 0;
        for (int i = 0; i < totalSlots; i++)
        {
            double x = columnOffset + i * colStep;
            for (int s = 0; s < guaranteed; s++)
                _columns.Add(new GlyphColumn(i, x, size.Height, cell, effectiveSettings, padding));
            if (rnd.NextDouble() < extraProb || (guaranteed == 0 && MessageRow?.Contains(i) == true))
                _columns.Add(new GlyphColumn(i, x, size.Height, cell, effectiveSettings, padding));
        }

        // Only the settings editor needs immediate feedback while dragging sliders.
        if (QuickPreview)
            foreach (var column in _columns) column.PopulateSettingsPreview();
        else
            GlyphColumn.ScheduleEntries(_columns, size.Height, cell, effectiveSettings, rnd);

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
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        EnsureFrameBuffer();
        if (_frameBuffer is null) return;

        ComposeFrame(_frameBuffer);
        dc.DrawImage(_frameBuffer, new Rect(0, 0, ActualWidth, ActualHeight));
        DrawOverlay(dc);
    }

    private unsafe void ComposeFrame(WriteableBitmap frame)
    {
        frame.Lock();
        try
        {
            byte* basePtr = (byte*)frame.BackBuffer;
            int stride = frame.BackBufferStride;

            double cell = _cellPixels;
            var (fg, head) = Palette();

            if (_currentDirtyTiles is null || _previousDirtyTiles is null) return;

            // Pass 1 — mark tiles occupied by the current frame. The union of
            // current and previous tiles covers both drawing and erasure.
            _currentDirtyTiles.Clear();
            // One conservative rectangle per stream, including the extra
            // bottom row used by fractional vertical positioning.
            foreach (var col in _columns)
            {
                int x = Math.Max(0, (int)Math.Round(col.X));
                if (_settings.ShowGlow)
                {
                    int radius = _atlas.GlowRadius;
                    int side = _atlas.CellPixelSize + 2 * radius;
                    _currentDirtyTiles.Mark(new Int32Rect(x - radius, Position(col.HeadY).Row - radius, side, side + 1));
                }
                int right = Math.Min(_pixelWidth, x + _atlas.CellPixelSize);
                int top = Math.Max(0, (int)Math.Floor(col.HeadY - (col.TrailLength - 1) * cell));
                int bottom = Math.Min(_pixelHeight, (int)Math.Floor(col.HeadY) + _atlas.CellPixelSize + 1);
                if (top < bottom && x < right)
                    _currentDirtyTiles.Mark(new Int32Rect(x,top,right-x,bottom-top));
            }

            bool lightMessage = _settings.ShowGlow && MessageRow is { Lit: > 0, Alpha: > .4 };
            if (lightMessage)
                foreach (var halo in _letterHalos) _currentDirtyTiles.Mark(halo.Bounds);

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

            foreach (var col in _columns)
                DrawColumn(basePtr, stride, col, cell, fg, head);

            if (lightMessage)
            {
                var row = MessageRow!;
                byte strength = (byte)Math.Round(255 * .7 * row.Alpha);
                var tint = Table(fg);
                for (int i = 0; i < _letterHalos.Length; i++)
                {
                    if ((row.Lit & (1u << i)) == 0) continue;
                    var (mask, bounds) = _letterHalos[i];
                    BlendGlyph(basePtr, stride, _pixelWidth, _pixelHeight, mask, bounds.X, bounds.Y, strength, tint);
                }
            }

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
            new Span<uint>(row, rectangle.Width).Fill(0xFF000000);
        }
    }

    internal static (int Row, int Phase) Position(double y)
    {
        int units = (int)Math.Floor(y * GlyphAtlas.Phases + .5);
        // Arithmetic shift rounds negative screen coordinates down.
        return (units >> 3, units & (GlyphAtlas.Phases - 1));
    }

    private unsafe void DrawColumn(byte* frameBase, int stride, GlyphColumn col, double cell,
        Color fg, Color head)
    {
        if (_settings.Chromafall)
        {
            fg = ColorPresetPalette.Foreground(col.Tint);
            head = ColorPresetPalette.Head(col.Tint);
        }
        var trailTable = Table(fg);
        int x = (int)Math.Round(col.X);
        for (int i = 0; i < col.TrailLength; i++)
        {
            var (y, phase) = Position(col.HeadY - i * cell);
            if (i == 0 && _settings.ShowGlow)
            {
                int r = _atlas.GlowRadius;
                if (y + _atlas.CellPixelSize + r + 1 > 0 && y - r < _pixelHeight)
                    BlendGlyph(frameBase, stride, _pixelWidth, _pixelHeight,
                        _atlas.Halo(col.Glyphs[0], phase), x - r, y - r, 204,
                        col.FlashTimer > 0 ? Table(Colors.White) : trailTable);
            }
            if (y + _atlas.CellPixelSize + 1 <= 0) break;
            if (y >= _pixelHeight) continue;
            byte alpha = i == 0 ? (byte)255 : col.TrailOpacities[i];
            if (alpha == 0) continue;
            var mask = _atlas.Mask(col.Glyphs[i], phase);
            var color = i != 0 ? trailTable : Table(col.FlashTimer > 0 ? Colors.White : head);
            BlendGlyph(frameBase, stride, _pixelWidth, _pixelHeight, mask, x, y, alpha, color);
        }
    }

    // Reuse the 256 possible premultiplied colors for each active tint.
    // Spectrafall changes hues over time, so bound the cache.
    private readonly Dictionary<Color,uint[]> _tintTables = new();
    private uint[] Table(Color tint)
    {
        if (_tintTables.TryGetValue(tint, out var table)) return table;
        if (_tintTables.Count >= 64) _tintTables.Clear();
        table = new uint[256];
        for (int a = 0; a < 256; a++)
            table[a] = 0xff000000u | (uint)((tint.R*a/255 << 16) | (tint.G*a/255 << 8) | tint.B*a/255);
        return _tintTables[tint] = table;
    }

    private static unsafe void BlendGlyph(byte* frameBase, int frameStride, int frameWidth, int frameHeight,
        GlyphRaster glyph, int destX, int destY, byte scaledAlpha, uint[] table)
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
                    int alpha = srcRow[3] * scaledAlpha / 255;
                    uint source = table[alpha];
                    if (*(uint*)dstRow == 0xff000000u || alpha == 255)
                        *(uint*)dstRow = source;
                    else
                    {
                        int inverse = 255 - alpha;
                        dstRow[0] = (byte)((byte)source + dstRow[0] * inverse / 255);
                        dstRow[1] = (byte)((byte)(source >> 8) + dstRow[1] * inverse / 255);
                        dstRow[2] = (byte)((byte)(source >> 16) + dstRow[2] * inverse / 255);
                    }
                    srcRow += 4;
                    dstRow += 4;
                }
            }
        }
    }
}
