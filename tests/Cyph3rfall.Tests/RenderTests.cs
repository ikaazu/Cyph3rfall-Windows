using Cyph3rfall.Rendering;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Cyph3rfall.Tests;

public class RenderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClockUsesMacHighlightAndDateUsesRain(bool translucent)
    {
        foreach (var preset in Enum.GetValues<ColorPreset>())
        {
            var trail = ColorPresetPalette.Foreground(preset);
            var head = ColorPresetPalette.Head(preset);
            var colors = RainCanvas.ClockColors((trail,head),true,translucent);
            Assert.Equal(Color.FromArgb((byte)(translucent ? 209 : 255),head.R,head.G,head.B),colors.Time);
            Assert.Equal(Color.FromArgb((byte)(translucent ? 166 : 255),trail.R,trail.G,trail.B),colors.Date);
            Assert.True(head.R + head.G + head.B > trail.R + trail.G + trail.B);
        }
    }

    [Fact]
    public void ClockMovementRemainsSubtleAt4K()
    {
        var previous = RainCanvas.ClockCenter(3840,2160,0);
        for (int t = 1; t <= 3600; t++)
        {
            var center = RainCanvas.ClockCenter(3840,2160,t);
            Assert.InRange(center.X,1902,1938);
            Assert.InRange(center.Y,463,488);
            Assert.InRange((center-previous).Length,0,.2);
            previous = center;
        }
        Assert.True((RainCanvas.ClockCenter(3840,2160,165)-RainCanvas.ClockCenter(3840,2160,0)).Length > 16);
    }

    [Theory]
    [InlineData(.5, true, false)]
    [InlineData(1, false, true)]
    [InlineData(2, true, true)]
    public void StartupEntersOnlyFromAbove(double speed, bool glow, bool classic)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var rain = new RainCanvas { Settings = new() { SpeedMultiplier = speed,
                    ShowGlow = glow, ClassicDenseMode = classic, Density = 3,
                    MessageEnabled = true, Message = "WAKE UP NEO" } };
                rain.Measure(new Size(960,720));
                rain.Arrange(new Rect(0,0,960,720));
                rain.UpdateLayout();
                int[] Capture()
                {
                    rain.InvalidateVisual();
                    rain.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(960,720,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(rain);
                    var pixels = new int[960*720];
                    bitmap.CopyPixels(pixels,960*4,0);
                    return pixels;
                }
                Assert.NotEmpty(rain.Columns);
                Assert.All(rain.Columns, c => Assert.True(c.HeadY < -16));
                Assert.True(Capture().All(p => (p & 0xffffff) == 0));
                Assert.Equal(0u, rain.MessageRow!.Lit);
                double padding = glow ? 10 : 0;
                Assert.Contains(rain.Columns, c => c.HeadY < -17 - padding - c.Speed * 720 / (220 * speed));
                var first = rain.Columns.Min(c => -c.HeadY / c.Speed);
                rain.Tick(first);
                var entering = Capture();
                Assert.Contains(entering.Take(960*32), p => (p & 0xffffff) != 0);
                Assert.True(entering.Skip(960*32).All(p => (p & 0xffffff) == 0));
                Assert.Contains(rain.Columns, c => c.HeadY < -16);
                Assert.Equal(0u, rain.MessageRow.Lit);
                for (int i = 0; i < 1300 && rain.MessageRow.Lit == 0; i++) rain.Tick(1d/60);
                Assert.NotEqual(0u, rain.MessageRow.Lit);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    [Fact]
    public void AnimatedModesProduceVisibleChangingFrames()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var rain = new RainCanvas();
                rain.Measure(new Size(640,360));
                rain.Arrange(new Rect(0,0,640,360));
                rain.UpdateLayout();
                foreach (bool classic in new[] { true, false })
                {
                    rain.Settings = new() { ClassicDenseMode=classic, Density=2, SpeedMultiplier=.5 };
                    var column = rain.Columns[0];
                    double y = column.HeadY, slow = column.Speed;
                    rain.Settings = rain.Settings with { SpeedMultiplier=1 };
                    Assert.Same(column, rain.Columns[0]);
                    Assert.Equal(slow * 2, column.Speed);
                    rain.Settings = rain.Settings with { SpeedMultiplier=2 };
                    Assert.Equal(slow * 4, column.Speed);
                    Assert.Equal(y, column.HeadY);
                    int count = rain.Columns.Count;
                    rain.Settings = rain.Settings with { Density=4 };
                    Assert.Equal(classic ? count : count * 2, rain.Columns.Count);
                }
                rain.Settings = new();
                int[] Capture(bool advance = true)
                {
                    if (advance) rain.Tick(.1);
                    rain.InvalidateVisual();
                    rain.Measure(new Size(640,360));
                    rain.Arrange(new Rect(0,0,640,360));
                    rain.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(640,360,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(rain);
                    var pixels = new int[640*360];
                    bitmap.CopyPixels(pixels,640*4,0);
                    Assert.True(pixels.Count(p => (p & 0xffffff) != 0) > 100);
                    return pixels;
                }
                // Hold the same rain frame behind both styles.
                rain.Tick(4);
                var background = Capture();
                rain.Settings = new() { ShowClock=true, ShowDate=true };
                var translucent = Capture(false);
                rain.Settings = rain.Settings with { TranslucentClock=false };
                var solid = Capture(false);
                int blended = 0;
                for (int i=0; i<solid.Length; i++)
                {
                    if (i/640 >= 120) Assert.Equal(background[i],translucent[i]);
                    int green = (background[i] >> 8) & 255;
                    if ((solid[i] & 0xffffff) != 0xffffff || green >= 240) continue;
                    int actual = (translucent[i] >> 8) & 255;
                    if (Math.Abs(actual - (166 + green*89/255)) <= 3) blended++;
                }
                Assert.True(blended > 100);
                foreach (int mode in new[] {0,1,2})
                {
                    rain.Settings = new() { Chromafall = mode == 1, Spectrafall = mode == 2,
                        MessageEnabled = mode > 0, ShowClock = mode > 0, ShowDate = mode > 0,
                        ClockColorTiedToPreset = true, Message = "WATCH Ξ" };
                    rain.Tick(4);
                    Assert.False(Capture().SequenceEqual(Capture()));
                }
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.Null(error);
    }
}
