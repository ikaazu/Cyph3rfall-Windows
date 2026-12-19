using Cyph3rfall.Models;
using Cyph3rfall.Services;
using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

public class SaverTests
{
    [Theory]
    [InlineData("", "c", 0)]
    [InlineData("/S", "s", 0)]
    [InlineData("-c:714", "c", 714)]
    [InlineData("/p 820", "p", 820)]
    [InlineData("/P:7011", "p", 7011)]
    [InlineData("/p", "invalid", 0)]
    [InlineData("/p 0", "invalid", 0)]
    [InlineData("/s 1", "invalid", 0)]
    [InlineData("/x", "invalid", 0)]
    [InlineData("/tray", "tray", 0)]
    public void Parse(string input, string mode, int handle)
    {
        Assert.Equal(new SaverCommand(mode, handle),
            SaverCommand.Parse(input.Split(' ',StringSplitOptions.RemoveEmptyEntries)));
    }

    [Fact]
    public void ProfilesAreVisualOnly()
    {
        var settings = new Cyph3rfallSettings { Spectrafall=true, TranslucentClock=false, ClockSize=96, ShowDate=true,
            ColorPreset=ColorPreset.Purple, Message="Hello Ξ", HotkeyVirtualKey=83, IdleTimeoutSeconds=300 };
        string json = VisualProfile.Export(settings);
        Assert.DoesNotContain("Hotkey",json);
        Assert.DoesNotContain("Idle",json);
        Assert.Equal(settings.Normalize() with { HotkeyVirtualKey=-1, IdleTimeoutSeconds=0 }, VisualProfile.Import(json,new()));
    }

    [Fact]
    public void MacProfile()
    {
        var profile = VisualProfile.Import("""
            {"schemaVersion":1,"speed":2.5,"colorPreset":8,"clockSize":96,"columnSpacing":1,
             "classicDense":true,"chromafall":true,"message":"Hello","spectrafallSpeed":2}
            """,new());
        Assert.Equal(new Cyph3rfallSettings { SpeedMultiplier=2.5, ColorPreset=ColorPreset.Pink,
            ClockSize=96, ColumnSpacingIndex=1, ClassicDenseMode=true, Chromafall=true,
            Message="HELLO",SpectrafallSpeed=2 },profile);
    }

    [Fact]
    public void LimitUntrustedProfiles()
    {
        Assert.Throws<InvalidDataException>(() => VisualProfile.Import("""{"schemaVersion":2}""",new()));
        var s = VisualProfile.Import("""
            {"schemaVersion":1,"density":6000,"trailLength":-1,"colorPreset":23,"chromafall":true,
             "spectrafall":true,"clockFont":"http://example.com","HotkeyVirtualKey":83}
            """,new());
        Assert.Equal(new Cyph3rfallSettings { Density=5,TrailLength=4,Spectrafall=true },s);
    }
}
