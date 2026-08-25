using System.IO;
using Cyph3rfall.Models;
using Cyph3rfall.Rendering;
using Cyph3rfall.Services;
using Xunit;

namespace Cyph3rfall.Tests;

public class SettingsServiceTests
{
    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        string filePath = NewTemporaryFilePath();

        var loaded = new SettingsService(filePath).Load();

        Assert.Equal(Cyph3rfallSettings.Default, loaded);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        string filePath = NewTemporaryFilePath();
        var service = new SettingsService(filePath);
        var original = new Cyph3rfallSettings
        {
            GlyphSize = 20,
            TrailLength = 30,
            ShowGlow = false,
            ColorPreset = ColorPreset.Cyan,
            SpeedMultiplier = 1.5,
            Density = 2.0,
            ClassicDenseMode = true,
            ColumnSpacingIndex = 1,
            PrimaryDisplayOnly = true,
            IdleTimeoutSeconds = 600,
            HotkeyVirtualKey = 0x53, // 'S'
            HotkeyModifiers = 0x0001 | 0x0002, // MOD_ALT | MOD_CONTROL
        };

        try
        {
            service.Save(original);
            var loaded = service.Load();

            Assert.Equal(original, loaded);
        }
        finally
        {
            DeleteTemporaryDirectory(filePath);
        }
    }

    [Fact]
    public void Load_CorruptFile_FallsBackToDefaults()
    {
        string filePath = NewTemporaryFilePath();
        var dir = Path.GetDirectoryName(filePath)!;
        Directory.CreateDirectory(dir);

        try
        {
            File.WriteAllText(filePath, "{ not valid json ]]]");

            var loaded = new SettingsService(filePath).Load();

            Assert.Equal(Cyph3rfallSettings.Default, loaded);
        }
        finally
        {
            DeleteTemporaryDirectory(filePath);
        }
    }

    private static string NewTemporaryFilePath()
        => Path.Combine(Path.GetTempPath(), "Cyph3rfall.Tests", Guid.NewGuid().ToString("N"), "settings.json");

    private static void DeleteTemporaryDirectory(string filePath)
    {
        string? directory = Path.GetDirectoryName(filePath);
        if (directory is not null && Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
