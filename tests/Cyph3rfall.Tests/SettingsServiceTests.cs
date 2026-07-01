using System.IO;
using Cyph3rfall.Models;
using Cyph3rfall.Rendering;
using Cyph3rfall.Services;
using Xunit;

namespace Cyph3rfall.Tests;

public class SettingsServiceTests
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Cyph3rfall", "settings.json");

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        DeleteSettingsFileIfExists();

        var loaded = new SettingsService().Load();

        Assert.Equal(Cyph3rfallSettings.Default, loaded);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        var service = new SettingsService();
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
            DeleteSettingsFileIfExists();
        }
    }

    [Fact]
    public void Load_CorruptFile_FallsBackToDefaults()
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);

        try
        {
            File.WriteAllText(FilePath, "{ not valid json ]]]");

            var loaded = new SettingsService().Load();

            Assert.Equal(Cyph3rfallSettings.Default, loaded);
        }
        finally
        {
            DeleteSettingsFileIfExists();
        }
    }

    private static void DeleteSettingsFileIfExists()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }
}
