using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

public class RenderPixelSizeTests
{
    [Theory]
    [InlineData(1920, 1080, 1.0, 1920, 1080)]
    [InlineData(1920, 1080, 1.25, 2400, 1350)]
    [InlineData(2560, 1440, 1.5, 3840, 2160)]
    public void FromDips_ProducesPhysicalFramebufferDimensions(
        double width,
        double height,
        double scale,
        int expectedWidth,
        int expectedHeight)
    {
        Assert.Equal(
            new RenderPixelSize(expectedWidth, expectedHeight),
            RenderPixelSize.FromDips(width, height, scale, scale));
    }

    [Fact]
    public void FromDips_RoundsFractionalPixelsOutward()
    {
        Assert.Equal(
            new RenderPixelSize(126, 63),
            RenderPixelSize.FromDips(100.1, 50.2, 1.25, 1.25));
    }
}
