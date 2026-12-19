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
    private static readonly string DefaultDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cyph3rfall");
    private static readonly string DefaultFilePath = Path.Combine(DefaultDirectory, "settings.json");

    private readonly string _filePath;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsService(string? filePath = null)
    {
        _filePath = filePath ?? DefaultFilePath;
    }

    public Cyph3rfallSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return Cyph3rfallSettings.Default;
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<Cyph3rfallSettings>(json, JsonOptions)?.Normalize()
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
        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var temp = _filePath + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllText(temp, json);
            File.Move(temp, _filePath, true);
        }
        finally { File.Delete(temp); }
    }
}
