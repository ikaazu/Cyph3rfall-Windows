using Cyph3rfall.Models;
using Cyph3rfall.Rendering;
using Cyph3rfall.Services;
using Xunit;

namespace Cyph3rfall.Tests;

[Collection("Settings window")]
public class ClockFontsTests
{
    [Theory]
    [InlineData("Arial|Segoe UI|Gill Sans Nova|Gill Sans MT","Gill Sans MT")]
    [InlineData("Arial|Segoe UI|Gill Sans Nova","Gill Sans Nova")]
    [InlineData("Arial|Segoe UI","Segoe UI")]
    [InlineData("Consolas|Arial","Arial")]
    [InlineData("Consolas","Consolas")]
    public void UsesFirstAvailableFont(string names,string expected)
    {
        var fonts = new ClockFonts(names.Split('|'));
        var settings = new Cyph3rfallSettings();
        Assert.Equal("Gill Sans MT",settings.ClockFont);
        Assert.Equal(expected,fonts.Resolve(settings.ClockFont));
        Assert.Equal(expected,fonts.Resolve("Unavailable"));
    }

    [Theory]
    [InlineData("segoe ui","Segoe UI")]
    [InlineData("Consolas","Consolas")]
    [InlineData("Arial","Arial")]
    public void InstalledPreferencesWin(string preference,string expected)
    {
        var fonts = new ClockFonts(["Gill Sans MT","Gill Sans Nova","Segoe UI","Arial","Consolas"]);
        Assert.Equal(expected,fonts.Resolve(preference));
    }

    [Fact]
    public void MissingFontsSurviveVisualProfileRoundTrip()
    {
        var selected = new Cyph3rfallSettings { ClockFont = "My Font" };
        var profile = VisualProfile.Import(VisualProfile.Export(selected),new());
        Assert.Equal("Arial",new ClockFonts(["Arial"]).Resolve(profile.ClockFont));
        Assert.Equal("My Font",new ClockFonts(["My Font","Gill Sans MT"]).Resolve(profile.ClockFont));
    }

    [Fact]
    public void SettingsPickerAndPreviewRetainRequestedFont()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var fonts = ClockFonts.Installed;
                var actual = fonts.Resolve(ClockFonts.Default);
                foreach (var requested in new[] { ClockFonts.Default, actual, "Test Missing Typeface 104" })
                {
                    var dialog = new Cyph3rfall.Windows.SettingsWindow(new() { ClockFont = requested });
                    var picker = (System.Windows.Controls.ComboBox)dialog.FindName("Face");
                    var preview = (RainCanvas)dialog.FindName("Rain");
                    Assert.Equal(requested,picker.SelectedValue);
                    Assert.Equal(requested,preview.Settings.ClockFont);
                    Assert.Equal(actual,fonts.Resolve(preview.Settings.ClockFont));
                    Assert.Contains(actual,picker.SelectedItem.ToString());
                    dialog.Close();
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.Null(failure);
    }
}
