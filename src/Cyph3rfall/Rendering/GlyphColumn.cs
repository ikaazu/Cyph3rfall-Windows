using Cyph3rfall.Models;

namespace Cyph3rfall.Rendering;

/// <summary>
/// The pool of characters drawn in the rain. Ported from the macOS app's
/// matrixGlyphPool (GlyphColumn.swift): ~80% half-width katakana, ~12% symbols,
/// ~5% digits, ~3% uppercase Latin — achieved by weighting katakana 4x.
/// </summary>
public static class MatrixGlyphPool
{
    public static readonly char[] Glyphs = Build();

    private static char[] Build()
    {
        var katakana = new List<char>();
        for (int cp = 0xFF65; cp <= 0xFF9F; cp++)
            katakana.Add((char)cp);

        char[] symbols = "!@#$%&*+-=<>?|\\/:~^".ToCharArray();
        char[] digits = "0123456789".ToCharArray();
        char[] latin = "ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();

        var pool = new List<char>();
        for (int i = 0; i < 4; i++) pool.AddRange(katakana);
        pool.AddRange(symbols);
        pool.AddRange(symbols);
        pool.AddRange(digits);
        pool.AddRange(latin);
        return pool.ToArray();
    }

    public static char Random() => Glyphs[System.Random.Shared.Next(Glyphs.Length)];
}

/// <summary>
/// Model for one falling column of glyphs. Ported from GlyphColumn.swift.
/// Coordinate convention: y=0 is the top, y increases downward. HeadY is the
/// leading glyph; trail glyphs sit at HeadY - i*cellSize for i in 1..TrailLength-1.
///
/// Glyphs/BrightnessJitter capacity can exceed TrailLength — Reset() reuses
/// the existing arrays when the new trail is no longer than what's already
/// allocated, only growing (never shrinking) when a longer trail is needed.
/// With hundreds of columns continuously resetting as they cycle off-screen,
/// reallocating on every reset (trail length changes on most resets) was a
/// steady stream of small heap allocations — enough to trigger noticeable,
/// irregular GC-pause stutter on real hardware even after the render loop
/// itself was no longer the bottleneck. Callers must iterate only the first
/// TrailLength elements, not Glyphs.Length/BrightnessJitter.Length.
/// </summary>
public sealed class GlyphColumn
{
    public int ColumnIndex { get; }
    public double X { get; }

    public double HeadY { get; private set; }
    public double Speed { get; private set; }
    public int TrailLength { get; private set; }

    /// <summary>Capacity may exceed TrailLength — only read [0, TrailLength).</summary>
    public char[] Glyphs { get; private set; }

    /// <summary>Capacity may exceed TrailLength — only read [0, TrailLength).</summary>
    // Per-slot brightness multiplier (0.78 .. 1.22) for an organic flicker.
    public double[] BrightnessJitter { get; private set; }

    /// <summary>
    /// Final per-slot opacity on a 0..255 scale. Capacity may exceed
    /// TrailLength; only read [0, TrailLength).
    /// </summary>
    public byte[] TrailOpacities { get; private set; }

    // Persistent per-column dimming (0.55 .. 1.00) simulating rain depth.
    public double ColumnBrightness { get; }

    // While > 0 the head renders as pure white.
    public int FlashTimer { get; private set; }

    // Throttle glyph mutation to every 2 physics ticks.
    private int _mutationCounter;

    private readonly double _cellSize;
    private readonly double _viewHeight;

    public GlyphColumn(int columnIndex, double x, double viewHeight, double cellSize,
        Cyph3rfallSettings settings)
    {
        ColumnIndex = columnIndex;
        X = x;
        _viewHeight = viewHeight;
        _cellSize = cellSize;

        var rnd = System.Random.Shared;
        ColumnBrightness = Lerp(0.55, 1.00, rnd.NextDouble());

        int tl = Math.Max(4, settings.TrailLength + rnd.Next(-6, 11));
        TrailLength = tl;
        Glyphs = NewGlyphArray(tl);
        BrightnessJitter = NewJitterArray(tl);
        TrailOpacities = new byte[tl];
        Speed = Lerp(60, 220, rnd.NextDouble()) * settings.SpeedMultiplier;
        HeadY = -rnd.NextDouble() * (viewHeight + cellSize * tl);
        RecalculateTrailOpacities(tl);
    }

    public void Update(double dt)
    {
        HeadY += Speed * dt;

        var rnd = System.Random.Shared;
        _mutationCounter++;
        if (_mutationCounter >= 2)
        {
            _mutationCounter = 0;
            // Bounded by TrailLength (logical length), not Glyphs.Length
            // (capacity) — the tail beyond TrailLength is stale/unused.
            Glyphs[rnd.Next(TrailLength)] = MatrixGlyphPool.Random();
            int jitterIndex = rnd.Next(TrailLength);
            BrightnessJitter[jitterIndex] = Lerp(0.78, 1.22, rnd.NextDouble());
            TrailOpacities[jitterIndex] = CalculateTrailOpacity(jitterIndex, TrailLength);
        }

        if (FlashTimer > 0)
        {
            FlashTimer--;
        }
        else if (rnd.Next(0, 401) == 0)
        {
            FlashTimer = rnd.Next(2, 7); // ~33-100ms at 60fps
        }
    }

    public bool IsOffScreen => HeadY - (TrailLength - 1) * _cellSize > _viewHeight;

    public void Reset(Cyph3rfallSettings settings)
    {
        var rnd = System.Random.Shared;
        int newLength = Math.Max(4, settings.TrailLength + rnd.Next(-6, 11));
        Speed = Lerp(60, 220, rnd.NextDouble()) * settings.SpeedMultiplier;
        HeadY = -_cellSize * Lerp(1, 6, rnd.NextDouble());
        FlashTimer = 0;
        _mutationCounter = 0;

        // Reuse the existing arrays whenever they're already big enough —
        // avoids heap allocation on the hot path (called every time a column
        // wraps off the bottom of the screen, which happens continuously for
        // hundreds of columns; trail length is re-randomized on nearly every
        // reset, so allocating fresh arrays here was a steady stream of GC
        // pressure). Only grows, never shrinks — Glyphs.Length/BrightnessJitter
        // .Length is therefore capacity, not the logical trail length.
        if (newLength <= Glyphs.Length)
        {
            for (int i = 0; i < newLength; i++)
            {
                Glyphs[i] = MatrixGlyphPool.Random();
                BrightnessJitter[i] = Lerp(0.78, 1.22, rnd.NextDouble());
            }
        }
        else
        {
            Glyphs = NewGlyphArray(newLength);
            BrightnessJitter = NewJitterArray(newLength);
            TrailOpacities = new byte[newLength];
        }

        TrailLength = newLength;
        RecalculateTrailOpacities(newLength);
    }

    private static char[] NewGlyphArray(int length)
    {
        var arr = new char[length];
        for (int i = 0; i < length; i++) arr[i] = MatrixGlyphPool.Random();
        return arr;
    }

    private static double[] NewJitterArray(int length)
    {
        var arr = new double[length];
        for (int i = 0; i < length; i++) arr[i] = Lerp(0.78, 1.22, System.Random.Shared.NextDouble());
        return arr;
    }

    private void RecalculateTrailOpacities(int count)
    {
        for (int i = 0; i < count; i++)
            TrailOpacities[i] = CalculateTrailOpacity(i, count);
    }

    private byte CalculateTrailOpacity(int index, int count)
    {
        double fade = 1.0 - (double)index / count;
        double alpha = Math.Min(1.0, fade * fade * BrightnessJitter[index] * ColumnBrightness);
        return (byte)Math.Clamp((int)(alpha * 255.0 + 0.5), 0, 255);
    }

    private static double Lerp(double min, double max, double t) => min + (max - min) * t;
}
