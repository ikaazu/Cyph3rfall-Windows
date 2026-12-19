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
    public ColorPreset Tint { get; private set; } = (ColorPreset)System.Random.Shared.Next(9);
    internal void PopulateSettingsPreview() => HeadY = System.Random.Shared.NextDouble() * (_viewHeight + _cellSize * TrailLength);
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

    private const double MinSpeed = 60, MaxSpeed = 220;
    private readonly double _cellSize;
    private readonly double _viewHeight;

    public GlyphColumn(int columnIndex, double x, double viewHeight, double cellSize,
        Cyph3rfallSettings settings, int glowPadding = 0)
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
        Speed = Lerp(MinSpeed, MaxSpeed, rnd.NextDouble()) * settings.SpeedMultiplier;
        // Keep the entire glyph, subpixel row and halo above the top edge.
        HeadY = -Math.Ceiling(cellSize) - glowPadding - 1;
        RecalculateTrailOpacities(tl);
    }

    // Start as if each stream was already cycling, but render only its next
    // pass. The wait until that pass is independent of its new falling speed.
    internal static void ScheduleEntries(IReadOnlyList<GlyphColumn> columns,
        double height, double cell, Cyph3rfallSettings settings, Random random)
    {
        if (columns.Count == 0) return;
        // A pass ends when the last trail glyph clears the bottom. Average
        // over the same length variation and reset gap used by Reset().
        double meanTrail = 0;
        for (int delta = -6; delta <= 10; delta++)
            meanTrail += Math.Max(4, settings.TrailLength + delta) / 17d;
        double distance = height + (meanTrail - 1 + 3.5) * cell;
        double unit = distance / settings.SpeedMultiplier;

        // At a random instant, longer passes are more likely to be in flight.
        // For uniform speeds v, the fraction due by time t is the integral of
        // min(t, unit/v) divided by the integral of unit/v. Invert it once
        // per stream, spreading entries evenly without a left-to-right sweep.
        double total = unit * Math.Log(MaxSpeed / MinSpeed);
        int[] order = Enumerable.Range(0, columns.Count).ToArray();
        random.Shuffle(order);
        for (int i = 1; i < order.Length; i++)
        {
            double target = total * (i + random.NextDouble()) / order.Length;
            double low = 0, high = unit / MinSpeed;
            for (int step = 0; step < 20; step++)
            {
                double t = (low + high) / 2;
                double split = Math.Clamp(unit / t, MinSpeed, MaxSpeed);
                double due = t * (split - MinSpeed) + unit * Math.Log(MaxSpeed / split);
                if (due < target) low = t;
                else high = t;
            }
            var column = columns[order[i]];
            column.HeadY -= column.Speed * high;
        }
    }

    internal void ScaleSpeed(double ratio) => Speed *= ratio;

    public void Update(double dt) => Update(dt, 1);

    internal void Update(double dt, int effectSteps)
    {
        HeadY += Speed * dt;
        for (int i = 0; i < effectSteps; i++) UpdateEffects();
    }

    private void UpdateEffects()
    {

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
        Speed = Lerp(MinSpeed, MaxSpeed, rnd.NextDouble()) * settings.SpeedMultiplier;
        Tint = (ColorPreset)rnd.Next(9);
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
