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

    [Theory]
    [InlineData(.5, 2160, 24)]
    [InlineData(1, 2160, 24)]
    [InlineData(2, 1080, 16)]
    public void NewStreamsKeepEnteringUntilReplacementsCanArrive(double speed, int height, int cell)
    {
        var settings = Settings with { SpeedMultiplier = speed, TrailLength = 20 };
        var columns = Enumerable.Range(0,240)
            .Select(i => new GlyphColumn(i, i * cell, height, cell, settings, 10)).ToArray();
        GlyphColumn.ScheduleEntries(columns, height, cell, settings, new Random(17));
        double[] starts = columns.Select(c => (-cell - 11 - c.HeadY) / c.Speed).Order().ToArray();
        Assert.Equal(0, starts[0]);
        // No recycled stream can cover the screen faster than this.
        double earliestReturn = height / (220 * speed);
        for (int i = 0; i < 8; i++)
        {
            double begin = i * earliestReturn / 8;
            double end = (i + 1) * earliestReturn / 8;
            Assert.InRange(starts.Count(t => t >= begin && t < end), 10, 20);
        }
        Assert.True(starts.Last() > earliestReturn * 2);
    }

    [Fact]
    public void FourKStartupMatchesOngoingArrivalRate()
    {
        // 160 tracks at 24 pixels and 1.5 streams per track.
        var settings = Settings with { TrailLength = 20, Density = 1.5 };
        int[] arrivals = new int[12];
        for (int run = 0; run < 12; run++)
        {
            var streams = Enumerable.Range(0,240)
                .Select(i => new GlyphColumn(i,0,2160,24,settings,10)).ToArray();
            GlyphColumn.ScheduleEntries(streams,2160,24,settings,new Random(run));
            for (int tick = 0; tick < 3600; tick++)
                foreach (var stream in streams)
                {
                    var last = stream.HeadY;
                    stream.Update(1d/60,0);
                    if (last < 0 && stream.HeadY >= 0) arrivals[tick/300]++;
                    if (stream.IsOffScreen) stream.Reset(settings);
                }
        }
        double baseline = arrivals.Skip(6).Average();
        foreach (int count in arrivals.Take(6))
            Assert.InRange((double)count, baseline * .75, baseline * 1.25);
        if (Environment.GetEnvironmentVariable("CYPH_PREVIEW") is string folder)
            File.WriteAllText(Path.Combine(folder,"arrivals.txt"),string.Join(", ",arrivals.Select(n => n / 12d)));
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
