using Cyph3rfall.Rendering;

namespace Cyph3rfall.Models;

/// <summary>
/// Persisted user settings. Field defaults mirror the macOS app's
/// Cyph3rfallSettings.swift where the feature is in scope for Windows v1.
/// </summary>
public sealed record Cyph3rfallSettings
{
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
    public int IdleTimeoutSeconds { get; init; } = 300;

    // Global hotkey — VirtualKey -1 means unset
    public int HotkeyVirtualKey { get; init; } = -1;
    public uint HotkeyModifiers { get; init; } = 0;

    // Launch at login is NOT stored here — StartupService queries the Windows
    // Registry Run key directly as the single source of truth, avoiding drift
    // between a cached flag and actual Registry state.

    public static Cyph3rfallSettings Default => new();
}
