using System.Windows;

namespace Cyph3rfall.Rendering;

/// <summary>
/// Tracks changed framebuffer areas in fixed-size tiles and coalesces adjacent
/// tiles into upload rectangles. This preserves gaps between distant glyphs
/// instead of turning all changes into one screen-spanning bounding box.
/// </summary>
public sealed class DirtyTileMap
{
    public const int DefaultTileSize = 64;

    private readonly bool[] _tiles;
    private readonly int _columns;
    private readonly int _rows;
    private Dictionary<(int Start, int End), Int32Rect> _activeSpans = new();
    private Dictionary<(int Start, int End), Int32Rect> _nextSpans = new();

    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public int TileSize { get; }

    public DirtyTileMap(int pixelWidth, int pixelHeight, int tileSize = DefaultTileSize)
    {
        if (pixelWidth <= 0) throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        if (pixelHeight <= 0) throw new ArgumentOutOfRangeException(nameof(pixelHeight));
        if (tileSize <= 0) throw new ArgumentOutOfRangeException(nameof(tileSize));

        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        TileSize = tileSize;
        _columns = (pixelWidth + tileSize - 1) / tileSize;
        _rows = (pixelHeight + tileSize - 1) / tileSize;
        _tiles = new bool[_columns * _rows];
    }

    public void Clear() => Array.Clear(_tiles);

    public void Mark(Int32Rect rectangle)
    {
        int minX = Math.Clamp(rectangle.X, 0, PixelWidth);
        int minY = Math.Clamp(rectangle.Y, 0, PixelHeight);
        int maxX = Math.Clamp(rectangle.X + rectangle.Width, 0, PixelWidth);
        int maxY = Math.Clamp(rectangle.Y + rectangle.Height, 0, PixelHeight);
        if (minX >= maxX || minY >= maxY) return;

        int firstColumn = minX / TileSize;
        int lastColumn = (maxX - 1) / TileSize;
        int firstRow = minY / TileSize;
        int lastRow = (maxY - 1) / TileSize;

        for (int row = firstRow; row <= lastRow; row++)
        {
            int offset = row * _columns;
            for (int column = firstColumn; column <= lastColumn; column++)
                _tiles[offset + column] = true;
        }
    }

    /// <summary>
    /// Returns vertically and horizontally coalesced rectangles covering the
    /// union of this map and the previous frame's map.
    /// </summary>
    public List<Int32Rect> GetUnionRectangles(DirtyTileMap other)
    {
        var rectangles = new List<Int32Rect>();
        WriteUnionRectangles(other, rectangles);
        return rectangles;
    }

    /// <summary>
    /// Allocation-free steady-state variant used by the render loop. Supplied
    /// collection and internal dictionaries retain their capacity.
    /// </summary>
    public void WriteUnionRectangles(DirtyTileMap other, List<Int32Rect> destination)
    {
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(destination);
        if (PixelWidth != other.PixelWidth || PixelHeight != other.PixelHeight || TileSize != other.TileSize)
            throw new ArgumentException("Dirty tile maps must have identical dimensions.", nameof(other));

        destination.Clear();
        _activeSpans.Clear();
        _nextSpans.Clear();

        for (int row = 0; row < _rows; row++)
        {
            _nextSpans.Clear();
            int column = 0;

            while (column < _columns)
            {
                while (column < _columns && !IsSetInEither(other, row, column))
                    column++;
                if (column >= _columns) break;

                int start = column;
                while (column < _columns && IsSetInEither(other, row, column))
                    column++;
                int end = column;

                var key = (start, end);
                int rowY = row * TileSize;
                int rowHeight = Math.Min(TileSize, PixelHeight - rowY);
                if (_activeSpans.Remove(key, out var existing))
                {
                    existing.Height += rowHeight;
                    _nextSpans[key] = existing;
                }
                else
                {
                    int x = start * TileSize;
                    int width = Math.Min(PixelWidth, end * TileSize) - x;
                    _nextSpans[key] = new Int32Rect(x, rowY, width, rowHeight);
                }
            }

            destination.AddRange(_activeSpans.Values);
            (_activeSpans, _nextSpans) = (_nextSpans, _activeSpans);
        }

        destination.AddRange(_activeSpans.Values);
        _activeSpans.Clear();
        _nextSpans.Clear();
    }

    private bool IsSetInEither(DirtyTileMap other, int row, int column)
    {
        int index = row * _columns + column;
        return _tiles[index] || other._tiles[index];
    }
}
