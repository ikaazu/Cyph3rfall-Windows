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
/// Pre-renders each (glyph, colorID) pair into a RenderTargetBitmap so the hot
/// draw path is a cheap bitmap blit rather than a per-frame text layout call.
/// Ported from the macOS app's GlyphAtlas.swift (CGImage-based equivalent).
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

    private readonly record struct Key(char Char, int ColorId);

    private readonly Dictionary<Key, RenderTargetBitmap> _cache = new();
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
        _typeface = typeface;
        _fontSize = fontSize;
        _cache.Clear();
    }

    /// <summary>Discards all cached images. Call when color settings change.</summary>
    public void Invalidate() => _cache.Clear();

    /// <summary>
    /// Pre-renders all (char, colorID) pairs for the white flash slot and the
    /// given preset's foreground/head slots. Call before the first draw frame
    /// so the atlas is warm and draw() never falls back to lazy rendering.
    /// </summary>
    public void PrewarmPreset(ColorPreset preset, IEnumerable<char> glyphs)
    {
        var seen = new HashSet<char>();
        foreach (var c in glyphs)
        {
            if (!seen.Add(c)) continue;
            _ = ImageFor(c, WhiteId, Colors.White);
            _ = ImageFor(c, (int)preset * 2, ColorPresetPalette.Foreground(preset));
            _ = ImageFor(c, (int)preset * 2 + 1, ColorPresetPalette.Head(preset));
        }
    }

    /// <summary>
    /// Returns the cached bitmap for this glyph + colorID, rendering it on
    /// first call. Returns null only if the atlas hasn't been configured yet.
    /// </summary>
    public RenderTargetBitmap? ImageFor(char c, int colorId, Color color)
    {
        var key = new Key(c, colorId);
        if (_cache.TryGetValue(key, out var hit)) return hit;

        int size = (int)Math.Ceiling(_cellSize);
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
        bitmap.Freeze();

        _cache[key] = bitmap;
        return bitmap;
    }
}
