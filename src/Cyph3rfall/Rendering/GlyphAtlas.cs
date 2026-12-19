using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
// UseWPF + UseWindowsForms together pull in System.Drawing/System.Windows.Forms's
// implicit global usings alongside WPF's, making these names ambiguous — alias
// them explicitly toward the WPF versions.
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using FlowDirection = System.Windows.FlowDirection;

namespace Cyph3rfall.Rendering;

/// <summary>
/// Pre-renders each (glyph, colorID) pair into compact visible runs of
/// premultiplied-BGRA32 pixels, once, so the hot path is a CPU-side blend into
/// a shared frame buffer (see RainCanvas) rather than a per-glyph GPU draw call.
///
/// Earlier versions of this atlas cached RenderTargetBitmap objects and drew
/// each glyph as its own DrawingContext.DrawImage call — correct, but with
/// hundreds of columns and dozens of trail glyphs each, that's thousands of
/// individual GPU draw submissions per frame. On real hardware WPF absorbs
/// that fine; under a virtualized display adapter (e.g. Parallels) the GPU
/// pegs at 100% while the CPU sits idle. Caching compact runs here also avoids
/// scanning each glyph cell's transparent border while RainCanvas composites
/// the frame and hands the GPU exactly one draw call.
///
/// Color IDs mirror the macOS scheme, assigned by RainCanvas:
///   preset * 2      → foreground (trail) color for that preset
///   preset * 2 + 1  → head color for that preset
///   GlyphAtlas.WhiteId → pure white (flash)
///
/// All access happens on the UI thread (the render loop), so no locking is needed.
/// </summary>
public sealed class GlyphAtlas
{
    public const int WhiteId = 18;
    internal const int Phases = 8;
    private readonly Dictionary<char,GlyphRaster[]> _masks = new();

    private readonly Dictionary<char,GlyphRaster[]> _halos = new();
    internal int GlowRadius { get; private set; }

    internal void ConfigureGlow(int radius)
    {
        if (GlowRadius == radius) return;
        _halos.Clear();
        GlowRadius = radius;
    }

    internal GlyphRaster Halo(char glyph, int phase)
    {
        if (!_halos.TryGetValue(glyph, out var phases))
        {
            var blur = Blur(Mask(glyph, 0), CellPixelSize, GlowRadius);
            _halos[glyph] = phases = BuildPhases(blur, CellPixelSize + 2 * GlowRadius);
        }
        return phases[phase];
    }

    // Blur only the coverage, once per distinct glyph. A separable Gaussian
    // keeps the halo centered and lets every palette reuse the same mask.
    internal static GlyphRaster Blur(GlyphRaster glyph, int size, int radius)
    {
        int width = size + 2 * radius;
        var kernel = new double[2 * radius + 1];
        double sigma = radius / 2.5;
        for (int i = -radius; i <= radius; i++)
            kernel[i + radius] = Math.Exp(-.5 * i * i / (sigma * sigma));
        double total = kernel.Sum();
        for (int i = 0; i < kernel.Length; i++) kernel[i] /= total;

        var horizontal = new double[width * size];
        foreach (var run in glyph.Runs)
            for (int x = 0; x < run.Length; x++)
            {
                byte alpha = glyph.Pixels[run.PixelOffset + 4 * x + 3];
                int start = run.Y * width + run.X + x;
                for (int k = 0; k < kernel.Length; k++)
                    horizontal[start + k] += alpha * kernel[k];
            }

        var vertical = new double[width * width];
        for (int i = 0; i < horizontal.Length; i++)
        {
            if (horizontal[i] == 0) continue;
            for (int k = 0; k < kernel.Length; k++)
                vertical[i + k * width] += horizontal[i] * kernel[k];
        }
        var pixels = new byte[vertical.Length * 4];
        for (int i = 0; i < vertical.Length; i++)
            pixels.AsSpan(i * 4, 4).Fill((byte)Math.Round(vertical[i]));
        return GlyphRaster.FromPbgra32(pixels, width);
    }

    internal GlyphRaster Mask(char c, int phase)
    {
        if (!_masks.TryGetValue(c, out var masks))
        {
            var original = RasterFor(c, WhiteId, Colors.White)!;
            _masks[c] = masks = BuildPhases(original, CellPixelSize);
        }
        return masks[phase];
    }

    // Precompute area-weighted coverage once per character and size. The
    // extra row keeps the bottom of a glyph intact while crossing a pixel.
    internal static GlyphRaster[] BuildPhases(GlyphRaster original, int size)
    {
        var masks = new GlyphRaster[Phases];
        masks[0] = original;
        int stride = size + 1;
        var coverage = new byte[stride * stride];
        foreach (var run in original.Runs)
            for (int x = 0; x < run.Length; x++)
                coverage[run.Y * stride + run.X + x] = original.Pixels[run.PixelOffset + x*4 + 3];
        var pixels = new byte[stride * stride * 4];
        for (int phase = 1; phase < Phases; phase++)
        {
            for (int i = 0; i < coverage.Length; i++)
            {
                int previous = i < stride ? 0 : coverage[i - stride];
                byte a = (byte)((coverage[i] * (Phases-phase) + previous * phase + Phases/2) / Phases);
                pixels.AsSpan(i*4,4).Fill(a);
            }
            masks[phase] = GlyphRaster.FromPbgra32(pixels,stride);
        }
        return masks;
    }

    private readonly record struct Key(char Char, int ColorId);

    private readonly Dictionary<Key, GlyphRaster> _cache = new();

    public int CellPixelSize { get; private set; }
    private double _cellSize;
    private Typeface? _typeface;
    private double _fontSize;

    /// <summary>
    /// Call whenever cell size or font may have changed. Clears the cache
    /// only when a relevant property actually changed.
    /// </summary>
    public void Configure(double cellSize, Typeface typeface, double fontSize)
    {
        if (cellSize == _cellSize && Equals(typeface, _typeface) && fontSize == _fontSize) return;
        _cellSize = cellSize;
        CellPixelSize = (int)Math.Ceiling(cellSize);
        _typeface = typeface;
        _fontSize = fontSize;
        Invalidate();
    }

    /// <summary>Discards all cached glyphs. Call when color settings change.</summary>
    public void Invalidate() { _cache.Clear(); _masks.Clear(); _halos.Clear(); }

    /// <summary>
    /// Pre-renders all (char, colorID) pairs for the white flash slot and the
    /// given preset's foreground/head slots. Call before the first draw frame
    /// so the atlas is warm and the render loop never falls back to lazy
    /// rendering mid-frame.
    /// </summary>
    public void PrewarmPreset(ColorPreset preset, IEnumerable<char> glyphs)
    {
        var seen = new HashSet<char>();
        foreach (var c in glyphs)
        {
            if (!seen.Add(c)) continue;
            _ = RasterFor(c, WhiteId, Colors.White);
            _ = RasterFor(c, (int)preset * 2, ColorPresetPalette.Foreground(preset));
            _ = RasterFor(c, (int)preset * 2 + 1, ColorPresetPalette.Head(preset));
        }
    }

    /// <summary>
    /// Returns the cached compact raster for this glyph + colorID, rendering it
    /// on first call. Returns null only if the atlas hasn't been configured yet.
    /// </summary>
    public GlyphRaster? RasterFor(char c, int colorId, Color color)
    {
        var key = new Key(c, colorId);
        if (_cache.TryGetValue(key, out var hit)) return hit;

        int size = CellPixelSize;
        if (size <= 0 || _typeface is null) return null;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var formattedText = new FormattedText(
                c.ToString(),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                _typeface,
                _fontSize,
                new SolidColorBrush(color),
                1.0); // pixelsPerDip — off-screen render, 96 DPI baseline

            dc.DrawText(formattedText, new Point(0, 0));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        int stride = size * 4;
        var pixels = new byte[stride * size];
        bitmap.CopyPixels(pixels, stride, 0);

        var raster = GlyphRaster.FromPbgra32(pixels, size);
        _cache[key] = raster;
        return raster;
    }
}
