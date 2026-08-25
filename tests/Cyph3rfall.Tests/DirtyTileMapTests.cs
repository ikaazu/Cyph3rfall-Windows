using System.Windows;
using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

public class DirtyTileMapTests
{
    [Fact]
    public void GetUnionRectangles_MergesMatchingVerticalRuns()
    {
        var current = new DirtyTileMap(128, 128, 64);
        var previous = new DirtyTileMap(128, 128, 64);
        current.Mark(new Int32Rect(1, 1, 10, 100));

        var rectangles = current.GetUnionRectangles(previous);

        Assert.Equal([new Int32Rect(0, 0, 64, 128)], rectangles);
    }

    [Fact]
    public void GetUnionRectangles_PreservesDisconnectedRegions()
    {
        var current = new DirtyTileMap(256, 64, 64);
        var previous = new DirtyTileMap(256, 64, 64);
        current.Mark(new Int32Rect(1, 1, 2, 2));
        current.Mark(new Int32Rect(200, 1, 2, 2));

        var rectangles = current.GetUnionRectangles(previous);

        Assert.Equal(2, rectangles.Count);
        Assert.Contains(new Int32Rect(0, 0, 64, 64), rectangles);
        Assert.Contains(new Int32Rect(192, 0, 64, 64), rectangles);
    }

    [Fact]
    public void GetUnionRectangles_IncludesPreviousFrameForErasure()
    {
        var current = new DirtyTileMap(128, 64, 64);
        var previous = new DirtyTileMap(128, 64, 64);
        previous.Mark(new Int32Rect(70, 1, 10, 10));

        Assert.Equal(
            [new Int32Rect(64, 0, 64, 64)],
            current.GetUnionRectangles(previous));
    }

    [Fact]
    public void GetUnionRectangles_ClipsPartialEdgeTiles()
    {
        var current = new DirtyTileMap(100, 90, 64);
        var previous = new DirtyTileMap(100, 90, 64);
        current.Mark(new Int32Rect(99, 89, 1, 1));

        Assert.Equal(
            [new Int32Rect(64, 64, 36, 26)],
            current.GetUnionRectangles(previous));
    }
}
