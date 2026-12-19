using Cyph3rfall.Rendering;

namespace Cyph3rfall.Models;

/// <summary>
/// Persisted user settings. Field defaults mirror the macOS app's
/// Cyph3rfallSettings.swift where the feature is in scope for Windows v1.
/// </summary>
public sealed record Cyph3rfallSettings
{
    public bool Chromafall { get; init; }
    public bool Spectrafall { get; init; }
    public int SpectrafallSpeed { get; init; } = 1;
    public bool MessageEnabled { get; init; }
    public string Message { get; init; } = "";
    public bool ShowClock { get; init; }
    public bool TranslucentClock { get; init; } = true;
    public bool ShowDate { get; init; }
    public bool ClockColorTiedToPreset { get; init; }
    public string ClockFont { get; init; } = ClockFonts.Default;
    public double ClockSize { get; init; } = 80;

    public Cyph3rfallSettings Normalize() => this with
    {
        GlyphSize = Math.Clamp(GlyphSize,8,32),
        SpeedMultiplier = Math.Clamp(SpeedMultiplier,.1,4),
        Density = Math.Clamp(Density,.1,5),
        TrailLength = Math.Clamp(TrailLength,4,60),
        ColumnSpacingIndex = Math.Clamp(ColumnSpacingIndex,0,1),
        ColorPreset = Enum.IsDefined(ColorPreset) ? ColorPreset : ColorPreset.MatrixGreen,
        Chromafall = Chromafall && !Spectrafall,
        SpectrafallSpeed = Math.Clamp(SpectrafallSpeed,0,2),
        ClockSize = Math.Clamp(ClockSize,36,144),
        ClockFont = ClockFont is {Length: >0 and <=100} && !ClockFont.Any(c => char.IsControl(c) || ":/\\#".Contains(c)) ? ClockFont : ClockFonts.Default,
        Message = RainMessage.Normalize(Message),
        IdleTimeoutSeconds = Math.Clamp(IdleTimeoutSeconds,0,1800)
    };

    // Visual
    public double GlyphSize { get; init; } = 16;
    public int TrailLength { get; init; } = 22;
    public bool ShowGlow { get; init; } = true;
    public ColorPreset ColorPreset { get; init; } = ColorPreset.MatrixGreen;

    // Animation
    public double SpeedMultiplier { get; init; } = 1.0;
    public double Density { get; init; } = 1.5;
    public bool ClassicDenseMode { get; init; } = false;

    // Column spacing: 0 = Wide, 1 = Narrow
    public int ColumnSpacingIndex { get; init; } = 0;

    // Multi-monitor
    public bool PrimaryDisplayOnly { get; init; } = false;

    // Idle activation — 0 means never auto-activate
    public int IdleTimeoutSeconds { get; init; } = 0;

    // Global hotkey — VirtualKey -1 means unset
    public int HotkeyVirtualKey { get; init; } = -1;
    public uint HotkeyModifiers { get; init; } = 0;

    // Launch at login is NOT stored here — StartupService queries the Windows
    // Registry Run key directly as the single source of truth, avoiding drift
    // between a cached flag and actual Registry state.

    public static Cyph3rfallSettings Default => new();
}
