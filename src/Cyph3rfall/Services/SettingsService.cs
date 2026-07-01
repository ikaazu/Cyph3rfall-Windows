using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cyph3rfall.Models;

namespace Cyph3rfall.Services;

/// <summary>
/// Loads and saves <see cref="Cyph3rfallSettings"/> as JSON in %AppData%\Cyph3rfall.
/// </summary>
public sealed class SettingsService
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cyph3rfall");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public Cyph3rfallSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return Cyph3rfallSettings.Default;
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<Cyph3rfallSettings>(json, JsonOptions)
                   ?? Cyph3rfallSettings.Default;
        }
        catch
        {
            // Missing, unreadable, or corrupt file — fall back rather than crash.
            return Cyph3rfallSettings.Default;
        }
    }

    public void Save(Cyph3rfallSettings settings)
    {
        Directory.CreateDirectory(Dir);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(FilePath, json);
    }
}
