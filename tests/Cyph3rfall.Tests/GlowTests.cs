using Cyph3rfall.Rendering;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Cyph3rfall.Tests;

public class GlowTests
{
    [Fact]
    public void HaloIsCenteredSoftAndPadded()
    {
        var source = GlyphRaster.FromPbgra32([255,255,255,255],1);
        var blur = GlyphAtlas.Blur(source, 1, 5);
        int[,] alpha = new int[11,11];
        foreach (var run in blur.Runs)
            for (int i = 0; i < run.Length; i++)
                alpha[run.X+i,run.Y] = blur.Pixels[run.PixelOffset + i*4 + 3];
        Assert.True(alpha[5,5] > alpha[7,5] && alpha[7,5] > alpha[9,5] && alpha[9,5] > 0);
        Assert.Equal(alpha[7,5],alpha[3,5]);
        Assert.Equal(alpha[7,5],alpha[5,3]);
    }

    [Fact]
    public void ToggleRemovesBothHalosWithoutChangingTheRain()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                const int w = 960, h = 480;
                var canvas = new RainCanvas { QuickPreview = true, Settings = new() { MessageEnabled = true,
                    Message = "FOLLOW THE WHITE RABBIT", GlyphSize = 28, Density = 1.5,
                    TrailLength = 18, ShowGlow = false } };
                canvas.Measure(new Size(w,h));
                canvas.Arrange(new Rect(0,0,w,h));
                canvas.UpdateLayout();
                var row = canvas.MessageRow!;
                for (int i = 0; i < row.Letters.Length; i++) row.Cross(row.First+i, row.Y-1, row.Y+1);

                int[] Capture(bool enabled, string? label)
                {
                    canvas.Settings = canvas.Settings with { ShowGlow = enabled };
                    canvas.InvalidateVisual();
                    canvas.UpdateLayout();
                    var image = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
                    image.Render(canvas);
                    var pixels = new int[w*h];
                    image.CopyPixels(pixels,w*4,0);
                    if (label != null && Environment.GetEnvironmentVariable("GLOW_DIR") is string folder)
                    {
                        var png = new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(image));
                        using var file = File.Create(Path.Combine(folder,$"Cyph3rfall-1.0.5-{label}.png"));
                        png.Save(file);
                    }
                    return pixels;
                }
                var original = Capture(false,"Off");
                var lit = Capture(true,"Glow");
                Assert.Same(row,canvas.MessageRow);
                Assert.True(original.SequenceEqual(Capture(false,null)));
                Assert.True(lit.SequenceEqual(Capture(true,null)));
                int brighter = 0;
                for (int y = 304; y < 336; y++)
                    for (int x = 170; x < 790; x++)
                        if ((lit[y*w+x] & 0xff00) > (original[y*w+x] & 0xff00)) brighter++;
                Assert.True(brighter > 2000);
                row.Advance(2);
                Assert.True(row.Alpha < .4);
                Assert.False(Capture(true,null).SequenceEqual(Capture(false,null)));
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
