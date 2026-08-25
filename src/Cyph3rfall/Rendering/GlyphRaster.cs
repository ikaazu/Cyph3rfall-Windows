namespace Cyph3rfall.Rendering;

/// <summary>
/// A compact premultiplied-BGRA glyph. Only contiguous runs containing at
/// least one nontransparent pixel are stored, so the compositor never scans
/// the transparent area surrounding a character.
/// </summary>
public sealed class GlyphRaster
{
    public readonly record struct Run(int X, int Y, int Length, int PixelOffset);

    public byte[] Pixels { get; }
    public Run[] Runs { get; }
    public int NonTransparentPixelCount { get; }

    private GlyphRaster(byte[] pixels, Run[] runs, int nonTransparentPixelCount)
    {
        Pixels = pixels;
        Runs = runs;
        NonTransparentPixelCount = nonTransparentPixelCount;
    }

    /// <summary>Compacts one square Pbgra32 cell into visible row runs.</summary>
    public static GlyphRaster FromPbgra32(byte[] cellPixels, int cellSize)
    {
        ArgumentNullException.ThrowIfNull(cellPixels);
        if (cellSize <= 0) throw new ArgumentOutOfRangeException(nameof(cellSize));
        if (cellPixels.Length != checked(cellSize * cellSize * 4))
            throw new ArgumentException("Pixel data must contain one square Pbgra32 cell.", nameof(cellPixels));

        var runs = new List<Run>();
        var packedPixels = new List<byte>();
        int pixelCount = 0;

        for (int y = 0; y < cellSize; y++)
        {
            int x = 0;
            while (x < cellSize)
            {
                while (x < cellSize && cellPixels[(y * cellSize + x) * 4 + 3] == 0)
                    x++;

                if (x >= cellSize) break;

                int startX = x;
                while (x < cellSize && cellPixels[(y * cellSize + x) * 4 + 3] != 0)
                    x++;

                int length = x - startX;
                int pixelOffset = packedPixels.Count;
                int sourceOffset = (y * cellSize + startX) * 4;
                for (int i = 0; i < length * 4; i++)
                    packedPixels.Add(cellPixels[sourceOffset + i]);

                runs.Add(new Run(startX, y, length, pixelOffset));
                pixelCount += length;
            }
        }

        return new GlyphRaster(packedPixels.ToArray(), runs.ToArray(), pixelCount);
    }
}
