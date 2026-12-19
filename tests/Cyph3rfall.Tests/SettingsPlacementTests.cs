using System.Drawing;
using System.Windows.Interop;
using Cyph3rfall.Services;
using Cyph3rfall.Windows;
using Xunit;

namespace Cyph3rfall.Tests;

[Collection("Settings window")]
public class SettingsPlacementTests
{
    [Fact]
    public void UsesWorkingAreaAndKeepsTitleBarReachable()
    {
        var area = new Rectangle(-1920, 40, 1920, 1040);
        Assert.Equal(new Point(-1390,281), SettingsPlacement.Resolve(area,860,558,null));
        Assert.Equal(new Point(-1820,240), SettingsPlacement.Resolve(area,860,558,new("left",100,200)));
        Assert.Equal(new Point(-860,40), SettingsPlacement.Resolve(area,860,558,new("left",3200,-10)));
        Assert.Equal(area.Location, SettingsPlacement.Resolve(area,2000,1200,new("left",100,200)));
    }

    [Fact]
    public void DialogCentersThenRestoresAfterClosing()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                SettingsWindow Open()
                {
                    var dialog = new SettingsWindow(new(), new SettingsPlacement(path))
                        { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
                    dialog.Show();
                    dialog.UpdateLayout();
                    return dialog;
                }
                var first = Open();
                var handle = new WindowInteropHelper(first).Handle;
                var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                Assert.True(NativeMethods.GetWindowRect(handle, out var rect));
                Assert.InRange(Math.Abs(rect.Left + rect.Right - area.Left - area.Right), 0, 2);
                Assert.InRange(Math.Abs(rect.Top + rect.Bottom - area.Top - area.Bottom), 0, 2);
                int x = area.Left + 24, y = area.Top + 42;
                Assert.True(NativeMethods.SetWindowPos(handle,0,x,y,0,0,NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER));
                first.Close();
                Assert.True(File.Exists(path));
                var next = Open();
                Assert.True(NativeMethods.GetWindowRect(new WindowInteropHelper(next).Handle, out rect));
                next.Close();
                Assert.Equal(x,rect.Left);
                Assert.Equal(y,rect.Top);
                File.WriteAllText(path, """{"Device":"removed","X":12,"Y":12}""");
                var fallback = Open();
                Assert.True(NativeMethods.GetWindowRect(new WindowInteropHelper(fallback).Handle, out rect));
                fallback.Close();
                Assert.InRange(Math.Abs(rect.Left + rect.Right - area.Left - area.Right), 0, 2);
            }
            catch (Exception ex) { error = ex; }
            finally { File.Delete(path); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
