using System.Windows;
using System.Windows.Media;
using Cyph3rfall.Models;
// UseWPF + UseWindowsForms together pull in System.Drawing's implicit global
// usings alongside WPF's, making these names ambiguous — alias them explicitly.
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Brushes = System.Windows.Media.Brushes;

namespace Cyph3rfall.Rendering;

/// <summary>
/// Renders the Matrix rain animation. Ported from the macOS app's
/// Cyph3rfallView.swift, adapted to WPF's immediate-mode OnRender.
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

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, ActualWidth, ActualHeight));

        double cell = _settings.GlyphSize;
        int fgColorId = (int)_settings.ColorPreset * 2;
        int headColorId = (int)_settings.ColorPreset * 2 + 1;
        Color fg = ColorPresetPalette.Foreground(_settings.ColorPreset);
        Color head = ColorPresetPalette.Head(_settings.ColorPreset);

        foreach (var col in _columns)
            DrawColumn(dc, col, cell, fgColorId, headColorId, fg, head);
    }

    private void DrawColumn(DrawingContext dc, GlyphColumn col, double cell,
        int fgColorId, int headColorId, Color fg, Color head)
    {
        double viewH = ActualHeight;
        int count = col.Glyphs.Length;

        for (int i = 0; i < count; i++)
        {
            double glyphTop = col.HeadY - i * cell;
            if (glyphTop + cell <= 0 || glyphTop >= viewH) continue;

            var rect = new Rect(col.X, glyphTop, _columnStep, cell);

            if (i == 0)
            {
                // Head glyph — always full opacity.
                bool flash = col.FlashTimer > 0;
                int colorId = flash ? GlyphAtlas.WhiteId : headColorId;
                Color color = flash ? Colors.White : head;

                if (_settings.ShowGlow)
                    DrawGlowGlyph(dc, col.Glyphs[0], rect, colorId, color);
                else
                    DrawGlyph(dc, col.Glyphs[0], rect, colorId, color, 1.0);
            }
            else
            {
                double baseAlpha = Math.Max(0, Math.Pow(1.0 - (double)i / count, 2));
                double jitter = i < col.BrightnessJitter.Length ? col.BrightnessJitter[i] : 1.0;
                double alpha = Math.Min(1.0, baseAlpha * jitter * col.ColumnBrightness);
                if (alpha <= 0.003) continue;
                DrawGlyph(dc, col.Glyphs[i], rect, fgColorId, fg, alpha);
            }
        }
    }

    private void DrawGlyph(DrawingContext dc, char c, Rect rect, int colorId, Color color, double alpha)
    {
        var image = _atlas.ImageFor(c, colorId, color);
        if (image is null) return;

        if (alpha < 1.0) dc.PushOpacity(alpha);
        dc.DrawImage(image, rect);
        if (alpha < 1.0) dc.Pop();
    }

    /// <summary>
    /// Cheap halo effect for the head glyph only: draws the same cached bitmap
    /// twice more at increasing size and decreasing opacity underneath the
    /// sharp glyph. Avoids a true blur (WPF's software Effect pipeline doesn't
    /// scale to hundreds of live glyphs at 60fps), while still reading as glow
    /// since only one glyph per column pays the extra draw calls.
    /// </summary>
    private void DrawGlowGlyph(DrawingContext dc, char c, Rect rect, int colorId, Color color)
    {
        var image = _atlas.ImageFor(c, colorId, color);
        if (image is null) return;

        var center = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);

        DrawHalo(dc, image, center, rect.Width, rect.Height, 2.4, 0.12);
        DrawHalo(dc, image, center, rect.Width, rect.Height, 1.7, 0.22);
        dc.DrawImage(image, rect);
    }

    private static void DrawHalo(DrawingContext dc, ImageSource image, Point center,
        double baseWidth, double baseHeight, double scale, double opacity)
    {
        double w = baseWidth * scale;
        double h = baseHeight * scale;
        var rect = new Rect(center.X - w / 2, center.Y - h / 2, w, h);
        dc.PushOpacity(opacity);
        dc.DrawImage(image, rect);
        dc.Pop();
    }
}
