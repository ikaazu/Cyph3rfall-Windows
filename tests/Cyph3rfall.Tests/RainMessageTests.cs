using Cyph3rfall.Rendering;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Cyph3rfall.Tests;

public class RainMessageTests
{
    [Fact]
    public void OnlyPassingHeadsLightTheirOwnSlot()
    {
        var row = new RainMessage("ABC", 99, 1080, 16);
        Assert.Equal(720, row.Y);
        Assert.Equal(48, row.First);
        row.Cross(47, 719, 721);
        row.Cross(49, 600, 690);
        row.Cross(48, 750, 760);
        Assert.Equal(0u, row.Lit);
        row.Cross(50, 670, 780);
        row.Cross(50, 710, 720);
        row.Advance(120);
        Assert.Equal(4u, row.Lit);
        Assert.Equal(1, row.Alpha);
        row.Cross(48, 719, 721);
        Assert.Equal(5u, row.Lit);
        row.Cross(49, 719, 721);
        Assert.Equal(7u, row.Lit);
        row.Advance(1);
        Assert.Equal(.65, row.Alpha, 6);
        row.Advance(1.86);
        Assert.Equal(0u, row.Lit);
        row.Advance(7.99);
        row.Cross(49, 719, 721);
        Assert.Equal(0u, row.Lit);
        row.Advance(.02);
        row.Cross(49, 719, 721);
        Assert.Equal(2u, row.Lit);
        Assert.Equal(1, row.Alpha);
    }

    [Fact]
    public void CharactersUseSingleSlotsEvenWithCombiningMarks()
    {
        var row = new RainMessage(new string('a',29) + "e\u0301xyz", 80, 600, 20);
        Assert.Equal(30, row.Letters.Length);
        Assert.Equal("E\u0301", row.Letters.Last());
        Assert.Equal("A", row.Letters.First());
        Assert.Empty(new RainMessage("  ", 80, 600, 20).Letters);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void SparsePreviewCompletesThirtyTracksAndRendersAtTwoThirds(int spacing)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var canvas = new RainCanvas { Settings = new() { MessageEnabled = true,
                    Message = new string('M', 30), GlyphSize = 32, Density = .1,
                    ColumnSpacingIndex = spacing, SpeedMultiplier = 4, ShowGlow = false } };
                canvas.Measure(new Size(640,480));
                canvas.Arrange(new Rect(0,0,640,480));
                canvas.UpdateLayout();
                var row = Assert.IsType<RainMessage>(canvas.MessageRow);
                for (int i = 0; i < 1800 && row.Lit != (1u << 30) - 1; i++) canvas.Tick(1d/60);
                Assert.Equal((1u << 30) - 1, row.Lit);
                canvas.InvalidateVisual();
                canvas.UpdateLayout();
                var image = new RenderTargetBitmap(640,480,96,96,PixelFormats.Pbgra32);
                image.Render(canvas);
                var group = VisualTreeHelper.GetDrawing(canvas);
                var overlay = Assert.IsType<DrawingGroup>(group.Children.Last());
                Assert.Equal(30, overlay.Children.Count);
                var bounds = overlay.Bounds;
                Assert.InRange(bounds.Left + bounds.Width / 2, 318, 322);
                Assert.InRange(bounds.Top + bounds.Height / 2, 317, 323);
                Assert.InRange(bounds.Width, 600, 640);
                canvas.Settings = canvas.Settings with { Message = " " };
                Assert.Null(canvas.MessageRow);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
