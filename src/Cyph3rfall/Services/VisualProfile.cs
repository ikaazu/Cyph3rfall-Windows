using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cyph3rfall.Models;

namespace Cyph3rfall.Services;

// Mac schema v1 contains visual preferences only. Never import shortcut or startup settings.
public static class VisualProfile
{
    private static readonly Dictionary<string,string> Fields = new()
    {
        ["speed"]="SpeedMultiplier", ["density"]="Density", ["glyphSize"]="GlyphSize",
        ["trailLength"]="TrailLength", ["showGlow"]="ShowGlow", ["colorPreset"]="ColorPreset",
        ["chromafall"]="Chromafall", ["spectrafall"]="Spectrafall", ["spectrafallSpeed"]="SpectrafallSpeed",
        ["classicDense"]="ClassicDenseMode", ["columnSpacing"]="ColumnSpacingIndex",
        ["primaryDisplayOnly"]="PrimaryDisplayOnly", ["messageEnabled"]="MessageEnabled",
        ["message"]="Message", ["showClock"]="ShowClock", ["showDate"]="ShowDate",
        ["translucentClock"]="TranslucentClock",
        ["clockColorTiedToPreset"]="ClockColorTiedToPreset", ["clockFont"]="ClockFont", ["clockSize"]="ClockSize"
    };

    public static string Export(Cyph3rfallSettings settings)
    {
        var values = JsonSerializer.SerializeToNode(settings.Normalize())!;
        var profile = new JsonObject { ["schemaVersion"] = 1 };
        foreach (var (key,property) in Fields) profile[key] = values[property]?.DeepClone();
        return profile.ToJsonString(new() { WriteIndented = true });
    }

    public static Cyph3rfallSettings Import(string json, Cyph3rfallSettings basis)
    {
        if (json.Length > 1048576 || JsonNode.Parse(json) is not JsonObject profile ||
            profile["schemaVersion"]?.GetValue<int>() != 1 || !Fields.Keys.Any(profile.ContainsKey))
            throw new InvalidDataException("Choose a Cyph3rfall version 1 JSON profile.");
        var values = JsonSerializer.SerializeToNode(basis)!;
        foreach (var (key,property) in Fields)
            if (profile[key] is { } node) values[property] = node.DeepClone();
        return values.Deserialize<Cyph3rfallSettings>()!.Normalize();
    }
}
