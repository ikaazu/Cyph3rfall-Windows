using System.Windows.Media;
// UseWPF + UseWindowsForms together pull in System.Drawing's implicit global
// usings alongside WPF's, making Color ambiguous — alias it explicitly.
using Color = System.Windows.Media.Color;

namespace Cyph3rfall.Rendering;

/// <summary>
/// The 9 rain color presets. Enum order matches the macOS app's
/// Cyph3rfallSettings.ColorPreset raw values for potential future
/// settings-file compatibility between platforms.
/// </summary>
public enum ColorPreset
{
    MatrixGreen = 0,
    Amber       = 1,
    Cyan        = 2,
    White       = 3,
    Purple      = 4,
    Blue        = 5,
    Red         = 6,
    Orange      = 7,
    Pink        = 8,
}

/// <summary>
/// Foreground (trail) and head (bright leading glyph) colors for each preset.
/// Values are ported from the macOS app's exact RGB floats
/// (Cyph3rfallSettings.swift, ColorPreset.foregroundColor / .headColor).
/// </summary>
public static class ColorPresetPalette
{
    public static string DisplayName(ColorPreset preset) => preset switch
    {
        ColorPreset.MatrixGreen => "Green",
        ColorPreset.Amber       => "Amber",
        ColorPreset.Cyan        => "Cyan",
        ColorPreset.White       => "White",
        ColorPreset.Purple      => "Purple",
        ColorPreset.Blue        => "Blue",
        ColorPreset.Red         => "Red",
        ColorPreset.Orange      => "Orange",
        ColorPreset.Pink        => "Pink",
        _ => throw new ArgumentOutOfRangeException(nameof(preset)),
    };

    public static Color Foreground(ColorPreset preset) => preset switch
    {
        ColorPreset.MatrixGreen => Color.FromRgb(0,   224, 20),
        ColorPreset.Amber       => Color.FromRgb(255, 153, 0),
        ColorPreset.Cyan        => Color.FromRgb(0,   217, 242),
        ColorPreset.White       => Color.FromRgb(204, 204, 204),
        ColorPreset.Purple      => Color.FromRgb(148, 46,  224),
        ColorPreset.Blue        => Color.FromRgb(26,  102, 255),
        ColorPreset.Red         => Color.FromRgb(235, 20,  20),
        ColorPreset.Orange      => Color.FromRgb(255, 97,  0),
        ColorPreset.Pink        => Color.FromRgb(255, 51,  153),
        _ => throw new ArgumentOutOfRangeException(nameof(preset)),
    };

    public static Color Head(ColorPreset preset) => preset switch
    {
        ColorPreset.MatrixGreen => Color.FromRgb(217, 255, 217),
        ColorPreset.Amber       => Color.FromRgb(255, 235, 179),
        ColorPreset.Cyan        => Color.FromRgb(204, 255, 255),
        ColorPreset.White       => Color.FromRgb(255, 255, 255),
        ColorPreset.Purple      => Color.FromRgb(230, 199, 255),
        ColorPreset.Blue        => Color.FromRgb(173, 217, 255),
        ColorPreset.Red         => Color.FromRgb(255, 184, 184),
        ColorPreset.Orange      => Color.FromRgb(255, 209, 153),
        ColorPreset.Pink        => Color.FromRgb(255, 191, 224),
        _ => throw new ArgumentOutOfRangeException(nameof(preset)),
    };
}
