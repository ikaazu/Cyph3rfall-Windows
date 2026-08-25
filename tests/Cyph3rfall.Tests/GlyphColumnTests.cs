using Cyph3rfall.Models;
using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

public class GlyphColumnTests
{
    private static readonly Cyph3rfallSettings Settings = Cyph3rfallSettings.Default;

    [Fact]
    public void NewColumn_StartsAboveTheVisibleArea()
    {
        var col = new GlyphColumn(columnIndex: 0, x: 0, viewHeight: 800, cellSize: 16, Settings);

        Assert.True(col.HeadY <= 0);
    }

    [Fact]
    public void Update_MovesHeadDownwardBySpeedTimesDelta()
    {
        var col = new GlyphColumn(columnIndex: 0, x: 0, viewHeight: 800, cellSize: 16, Settings);
        double startY = col.HeadY;
        double speed = col.Speed;

        col.Update(dt: 1.0);

        Assert.Equal(startY + speed, col.HeadY, precision: 5);
    }

    [Fact]
    public void IsOffScreen_FalseWhileHeadIsWithinView()
    {
        var col = new GlyphColumn(columnIndex: 0, x: 0, viewHeight: 800, cellSize: 16, Settings);
        // Force the head to just past the top of the visible area.
        for (int i = 0; i < 100 && col.HeadY < 0; i++) col.Update(dt: 0.1);

        Assert.False(col.IsOffScreen);
    }

    [Fact]
    public void IsOffScreen_TrueOnceTrailClearsTheBottom()
    {
        var col = new GlyphColumn(columnIndex: 0, x: 0, viewHeight: 100, cellSize: 16, Settings);

        for (int i = 0; i < 10_000 && !col.IsOffScreen; i++) col.Update(dt: 0.1);

        Assert.True(col.IsOffScreen);
    }

    [Fact]
    public void Reset_MovesHeadBackAboveTheVisibleArea()
    {
        var col = new GlyphColumn(columnIndex: 0, x: 0, viewHeight: 100, cellSize: 16, Settings);
        for (int i = 0; i < 10_000 && !col.IsOffScreen; i++) col.Update(dt: 0.1);

        col.Reset(Settings);

        Assert.True(col.HeadY <= 0);
        Assert.False(col.IsOffScreen);
    }

    [Fact]
    public void Reset_NeverShrinksArrayCapacityAndNeverExceedsIt()
    {
        // Regression test: Reset() must reuse Glyphs/BrightnessJitter whenever
        // the new trail length fits within the existing capacity, only
        // growing (never reallocating smaller) — this is what stops hundreds
        // of continuously-resetting columns from generating a steady stream
        // of small heap allocations (and the GC-pause stutter that caused).
        var col = new GlyphColumn(columnIndex: 0, x: 0, viewHeight: 100, cellSize: 16, Settings);

        int previousCapacity = col.Glyphs.Length;
        for (int reset = 0; reset < 200; reset++)
        {
            for (int i = 0; i < 10_000 && !col.IsOffScreen; i++) col.Update(dt: 0.1);
            col.Reset(Settings);

            Assert.True(col.TrailLength <= col.Glyphs.Length,
                "TrailLength must never exceed the allocated capacity.");
            Assert.Equal(col.Glyphs.Length, col.BrightnessJitter.Length);
            Assert.Equal(col.Glyphs.Length, col.TrailOpacities.Length);
            Assert.True(col.Glyphs.Length >= previousCapacity,
                "Capacity must never shrink across resets.");
            previousCapacity = col.Glyphs.Length;
        }
    }

    [Fact]
    public void MatrixGlyphPool_IsNotEmptyAndWeightsKatakanaHeaviest()
    {
        Assert.NotEmpty(MatrixGlyphPool.Glyphs);

        int katakanaCount = MatrixGlyphPool.Glyphs.Count(c => c is >= '･' and <= 'ﾟ');
        Assert.True(katakanaCount > MatrixGlyphPool.Glyphs.Length / 2,
            "Katakana should dominate the glyph pool (weighted 4x in the source).");
    }
}
