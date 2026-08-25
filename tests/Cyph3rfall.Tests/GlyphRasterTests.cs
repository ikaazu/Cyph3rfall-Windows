using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

public class GlyphRasterTests
{
    [Fact]
    public void FromPbgra32_StoresOnlyVisibleRuns()
    {
        const int size = 4;
        var pixels = new byte[size * size * 4];
        SetPixel(pixels, size, 1, 1, 100);
        SetPixel(pixels, size, 2, 1, 200);
        SetPixel(pixels, size, 0, 3, 255);
        SetPixel(pixels, size, 3, 3, 255);

        var raster = GlyphRaster.FromPbgra32(pixels, size);

        Assert.Equal(4, raster.NonTransparentPixelCount);
        Assert.Equal(3, raster.Runs.Length);
        Assert.Equal(new GlyphRaster.Run(1, 1, 2, 0), raster.Runs[0]);
        Assert.Equal(new GlyphRaster.Run(0, 3, 1, 8), raster.Runs[1]);
        Assert.Equal(new GlyphRaster.Run(3, 3, 1, 12), raster.Runs[2]);
        Assert.Equal(16, raster.Pixels.Length);
    }

    [Fact]
    public void FromPbgra32_TransparentCellProducesNoRuns()
    {
        var raster = GlyphRaster.FromPbgra32(new byte[4 * 4 * 4], 4);

        Assert.Empty(raster.Runs);
        Assert.Empty(raster.Pixels);
        Assert.Equal(0, raster.NonTransparentPixelCount);
    }

    private static void SetPixel(byte[] pixels, int size, int x, int y, byte alpha)
    {
        int offset = (y * size + x) * 4;
        pixels[offset] = alpha;
        pixels[offset + 1] = alpha;
        pixels[offset + 2] = alpha;
        pixels[offset + 3] = alpha;
    }
}
