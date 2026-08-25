using System.Windows;
using System.Windows.Input;
using Cyph3rfall.Models;
using Cyph3rfall.Rendering;
using Cyph3rfall;
// UseWPF + UseWindowsForms together pull in System.Windows.Forms's implicit
// global usings alongside WPF's, making KeyEventArgs ambiguous — alias it.
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Cyph3rfall.Windows;

/// <summary>
/// Basic settings window — plain code-behind, apply-on-OK. No live preview
/// in v1. Ported in spirit from PreferencesWindowController.swift, scoped
/// down to the fields relevant for the Windows v1 feature set.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>Populated when the user clicks OK; null otherwise.</summary>
    public Cyph3rfallSettings? Result { get; private set; }

    // Fields not editable in this window (IdleTimeoutSeconds and LaunchAtLogin)
    // must be preserved from the original, not reset to defaults —
    // OkButton_Click applies its edits on top of this rather than Default.
    private readonly Cyph3rfallSettings _originalSettings;

    private int _hotkeyVirtualKey;
    private uint _hotkeyModifiers;
    private bool _isCapturingHotkey;

    public SettingsWindow(Cyph3rfallSettings settings)
    {
        InitializeComponent();
        _originalSettings = settings;
        ApplyToUi(settings);

        PreviewKeyDown += SettingsWindow_PreviewKeyDown;
    }

    private void ApplyToUi(Cyph3rfallSettings s)
    {
        foreach (ColorPreset preset in Enum.GetValues<ColorPreset>())
            ColorCombo.Items.Add(ColorPresetPalette.DisplayName(preset));
        ColorCombo.SelectedIndex = (int)s.ColorPreset;

        (s.SpeedMultiplier switch
        {
            <= 0.5 => SpeedSlow,
            >= 2.0 => SpeedFast,
            _ => SpeedNormal,
        }).IsChecked = true;

        DensitySlider.Value = s.Density;
        UpdateDensityLabel(s.Density);

        (s.GlyphSize switch
        {
            <= 10 => SizeSmall,
            >= 22 => SizeLarge,
            _ => SizeNormal,
        }).IsChecked = true;

        (s.TrailLength switch
        {
            <= 12 => TrailShort,
            >= 35 => TrailLong,
            _ => TrailNormal,
        }).IsChecked = true;

        (s.ColumnSpacingIndex == 1 ? ColumnsNarrow : ColumnsWide).IsChecked = true;

        GlowCheckbox.IsChecked = s.ShowGlow;
        DenseModeCheckbox.IsChecked = s.ClassicDenseMode;
        PrimaryDisplayCheckbox.IsChecked = s.PrimaryDisplayOnly;

        _hotkeyVirtualKey = s.HotkeyVirtualKey;
        _hotkeyModifiers = s.HotkeyModifiers;
        UpdateHotkeyDisplay();
    }

    private void DensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => UpdateDensityLabel(e.NewValue);

    private void UpdateDensityLabel(double density) => DensityLabel.Text = $"{(int)Math.Round(density * 100)}%";

    // ── Hotkey capture ────────────────────────────────────────────────────────

    private void RecordHotkeyButton_Click(object sender, RoutedEventArgs e)
    {
        _isCapturingHotkey = true;
        HotkeyDisplay.Text = "Press a key combination…";
    }

    private void ClearHotkeyButton_Click(object sender, RoutedEventArgs e)
    {
        _hotkeyVirtualKey = -1;
        _hotkeyModifiers = 0;
        UpdateHotkeyDisplay();
    }

    private void SettingsWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_isCapturingHotkey) return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Modifier-only presses don't complete a capture — wait for a real key.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                 or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        uint modifiers = 0;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) modifiers |= NativeMethods.MOD_ALT;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) modifiers |= NativeMethods.MOD_CONTROL;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) modifiers |= NativeMethods.MOD_SHIFT;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) modifiers |= NativeMethods.MOD_WIN;

        _hotkeyVirtualKey = KeyInterop.VirtualKeyFromKey(key);
        _hotkeyModifiers = modifiers;
        _isCapturingHotkey = false;
        UpdateHotkeyDisplay();

        e.Handled = true;
    }

    private void UpdateHotkeyDisplay()
    {
        if (_hotkeyVirtualKey < 0)
        {
            HotkeyDisplay.Text = "Not set";
            return;
        }

        var parts = new List<string>();
        if ((_hotkeyModifiers & NativeMethods.MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((_hotkeyModifiers & NativeMethods.MOD_ALT) != 0) parts.Add("Alt");
        if ((_hotkeyModifiers & NativeMethods.MOD_SHIFT) != 0) parts.Add("Shift");
        if ((_hotkeyModifiers & NativeMethods.MOD_WIN) != 0) parts.Add("Win");

        var key = KeyInterop.KeyFromVirtualKey(_hotkeyVirtualKey);
        parts.Add(key.ToString());

        HotkeyDisplay.Text = string.Join("+", parts);
    }

    // ── OK / Cancel ──────────────────────────────────────────────────────────

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        var speed = SpeedSlow.IsChecked == true ? 0.5 : SpeedFast.IsChecked == true ? 2.0 : 1.0;
        var glyphSize = SizeSmall.IsChecked == true ? 10 : SizeLarge.IsChecked == true ? 22 : 16;
        var trailLength = TrailShort.IsChecked == true ? 12 : TrailLong.IsChecked == true ? 35 : 22;

        Result = _originalSettings with
        {
            ColorPreset = (ColorPreset)ColorCombo.SelectedIndex,
            SpeedMultiplier = speed,
            Density = DensitySlider.Value,
            GlyphSize = glyphSize,
            TrailLength = trailLength,
            ColumnSpacingIndex = ColumnsNarrow.IsChecked == true ? 1 : 0,
            ShowGlow = GlowCheckbox.IsChecked == true,
            ClassicDenseMode = DenseModeCheckbox.IsChecked == true,
            PrimaryDisplayOnly = PrimaryDisplayCheckbox.IsChecked == true,
            HotkeyVirtualKey = _hotkeyVirtualKey,
            HotkeyModifiers = _hotkeyModifiers,
        };

        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
