using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

public class SmoothMotionTests
{
    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(165)]
    [InlineData(240)]
    public void EveryRefreshMovesWithoutSpeedingUpEffects(int hz)
    {
        var clock = new FixedStepFrameScheduler();
        var column = new GlyphColumn(0,0,2160,20,new());
        double start = column.HeadY;
        int steps = 0;
        clock.Advance(TimeSpan.Zero);
        for (int i=1; i<=hz; i++)
        {
            int count = clock.Advance(TimeSpan.FromSeconds((double)i/hz));
            steps += count;
            double previous = column.HeadY;
            column.Update(clock.ElapsedSeconds,count);
            Assert.True(column.HeadY > previous);
            var (row,phase) = RainCanvas.Position(column.HeadY);
            Assert.InRange(Math.Abs(row + phase/8d - column.HeadY),0,.062501);
        }
        Assert.Equal(start + column.Speed,column.HeadY,4);
        Assert.InRange(steps,59,60);
    }

    [Fact]
    public void DuplicatesAndPausesNeverCauseLargeJumps()
    {
        var clock = new FixedStepFrameScheduler();
        clock.Advance(TimeSpan.Zero);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.InRange(clock.ElapsedSeconds,.049,.051);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(0,clock.ElapsedSeconds);
        clock.Reset();
        Assert.Equal(0,clock.ElapsedSeconds);
    }

    [Fact]
    public void FractionalMasksKeepLastRowVisible()
    {
        var original = GlyphRaster.FromPbgra32([255,255,255,255],1);
        var masks = GlyphAtlas.BuildPhases(original,1);
        Assert.Same(original,masks[0]);
        for (int i=1;i<8;i++)
        {
            var raster = masks[i];
            Assert.Equal(2,raster.Runs.Length);
            Assert.Equal(1,raster.Runs[1].Y);
            Assert.InRange(raster.Pixels[3]+raster.Pixels[7],254,256);
            Assert.InRange(Math.Abs(raster.Pixels[7]/255d-i/8d),0,.003);
        }
    }
}
