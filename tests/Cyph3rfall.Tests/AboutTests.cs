using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cyph3rfall.Services;
using Cyph3rfall.Windows;
using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

[Collection("Settings window")]
public class AboutTests
{
    [Fact]
    public void UpdateMessages()
    {
        Assert.Contains("latest", ReleaseCheck.Describe("v" + ReleaseCheck.Current));
        Assert.Contains("latest", ReleaseCheck.Describe("v1.0.0"));
        Assert.Contains("available", ReleaseCheck.Describe("v99.0.0"));
        Assert.Contains("Could not", ReleaseCheck.Describe("preview"));
    }

    private static T? FindChild<T>(DependencyObject root, Predicate<T> matches) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root,i);
            if (child is T value && matches(value)) return value;
            if (FindChild(child,matches) is T found) return found;
        }
        return null;
    }

    [Theory]
    [InlineData(.1,.5)]
    [InlineData(1,1)]
    [InlineData(1.5000000000000002,1)]
    [InlineData(1.6,2)]
    [InlineData(4,2)]
    public void OlderSliderSpeedsChooseNearestPreset(double old, double expected) =>
        Assert.Equal(expected,SettingsWindow.NearestSpeed(old));

    [Fact]
    public void SettingsThemesAndTabs()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
#pragma warning disable WPF0001
                foreach (var theme in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    var dialog = new SettingsWindow(new() { IdleTimeoutSeconds = 120 }, new SettingsPlacement(file))
                        { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
                    Assert.Equal(ThemeMode.System,dialog.ThemeMode);
                    dialog.ThemeMode = theme;
                    dialog.Show();
                    var tabs = (TabControl)dialog.FindName("Tabs");
                    var visible = tabs.Items.Cast<TabItem>().Where(t => t.Visibility == Visibility.Visible).ToArray();
                    Assert.Equal(new[] {"Rain","Message","Clock","Profiles","About"}, visible.Select(t => t.Header.ToString()));
                    Assert.Equal(2, ((Slider)dialog.FindName("Idle")).Value);
                    Assert.Contains(ReleaseCheck.Current.ToString(), ((TextBlock)dialog.FindName("AboutVersion")).Text);
                    var mode = (ComboBox)dialog.FindName("Mode");
                    var cycle = (ComboBox)dialog.FindName("Cycle");
                    var speed = (ComboBox)dialog.FindName("Speed");
                    Assert.Equal(1d,speed.SelectedValue);
                    Assert.Equal(3,speed.Items.Count);
                    Assert.False(cycle.IsVisible);
                    mode.SelectedIndex = 2;
                    Assert.True(cycle.IsVisible);
                    cycle.SelectedIndex = 0;
                    speed.SelectedIndex = 2;
                    foreach (int index in new[] { 1, 0, 2 })
                    {
                        mode.SelectedIndex = index;
                        Assert.Equal(index == 2,cycle.IsVisible);
                        Assert.Equal(0,cycle.SelectedIndex);
                        Assert.Equal(2d,speed.SelectedValue);
                    }
                    speed.SelectedIndex = 0;
                    Assert.Equal(.5,speed.SelectedValue);
                    speed.SelectedIndex = cycle.SelectedIndex = 1;
                    mode.SelectedIndex = theme == ThemeMode.Dark ? 0 : 2;
                    var classic = (CheckBox)dialog.FindName("Classic");
                    var density = (Slider)dialog.FindName("Density");
                    density.Value = 2;
                    classic.IsChecked = true;
                    Assert.True(density.IsEnabled);
                    Assert.Equal(1d, density.Value);
                    classic.IsChecked = false;
                    Assert.Equal(2d, density.Value);
                    classic.IsChecked = true;
                    density.Value = 2.5;
                    Assert.False(classic.IsChecked);
                    Assert.Equal(2.5, density.Value);
                    density.Value = 1.5;
                    var picker = (ComboBox)dialog.FindName("Preset");
                    var title = (TextBlock)dialog.FindName("Brand");
                    Assert.Equal($"for Windows    /    Version: {ReleaseCheck.Current}", ((TextBlock)dialog.FindName("SidebarVersion")).Text);
                    picker.IsDropDownOpen = true;
                    picker.UpdateLayout();
                    foreach (var color in Enum.GetValues<ColorPreset>())
                    {
                        var item = Assert.IsType<ComboBoxItem>(picker.ItemContainerGenerator.ContainerFromIndex((int)color));
                        item.UpdateLayout();
                        var swatch = FindChild<Border>(item, b => b.Width == 18);
                        Assert.NotNull(swatch);
                        Assert.Equal(ColorPresetPalette.Foreground(color), Assert.IsType<SolidColorBrush>(swatch.Background).Color);
                        Assert.NotNull(FindChild<TextBlock>(item, t => t.Text == ColorPresetPalette.DisplayName(color)));
                    }
                    picker.IsDropDownOpen = false;
                    foreach (var color in Enum.GetValues<ColorPreset>())
                    {
                        picker.SelectedIndex = (int)color;
                        dialog.UpdateLayout();
                        Assert.Equal(ColorPresetPalette.Foreground(color), Assert.IsType<SolidColorBrush>(title.Foreground).Color);
                    }
                    picker.SelectedIndex = theme == ThemeMode.Dark ? 0 : 2;
                    var rain = (RainCanvas)dialog.FindName("Rain");
                    ((Slider)dialog.FindName("Glyph")).Value = 24;
                    rain.Settings = rain.Settings with { Spectrafall = mode.SelectedIndex == 2, ColorPreset = (ColorPreset)picker.SelectedIndex, GlyphSize = 24 };
                    foreach (var tab in visible)
                    {
                        tabs.SelectedItem = tab;
                        dialog.UpdateLayout();
                        var view = (FrameworkElement)dialog.Content;
                        var bounds = rain.TransformToAncestor(view).TransformBounds(new Rect(rain.RenderSize));
                        Assert.True(bounds.Width > 0);
                        Assert.Equal(4d / 3, bounds.Width / bounds.Height, 5);
                        var image = new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
                        image.Render(view);
                        var background = Assert.IsType<SolidColorBrush>(((Grid)view).Background).Color;
                        var foreground = Assert.IsType<SolidColorBrush>(((TextBlock)dialog.FindName("AboutVersion")).Foreground).Color;
                        Assert.Equal(theme == ThemeMode.Dark, background.G < 128);
                        Assert.True(Math.Abs(foreground.G - background.G) > 100);
                        if (Environment.GetEnvironmentVariable("CYPH_PREVIEW") is string folder)
                        {
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(image));
                            using var output = File.Create(Path.Combine(folder,$"{theme}-{tab.Header}.png"));
                            encoder.Save(output);
                        }
                    }
                    dialog.Close();
                }
#pragma warning restore WPF0001
            }
            catch (Exception ex) { error = ex; }
            finally { File.Delete(file); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
