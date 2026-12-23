#if DEBUG
using System.Windows.Forms;
using Umbrapen.Platform;

namespace Umbrapen.App.Tests;

/// <summary>Reads the test PC's own monitor, here because the app takes the pen's monitor from Windows Forms.</summary>
public sealed class MainMonitorTests
{
    [Fact]
    public void The_main_monitor_is_the_one_that_the_pen_is_made_for()
    {
        var all = SystemInformation.VirtualScreen;
        var main = Screen.PrimaryScreen!;

        var read = MainMonitor.Read();

        Assert.NotNull(read);
        var edges = read.Value.Edges;
        Assert.Equal(main.DeviceName, read.Value.Device);
        Assert.Equal(
            (main.Bounds.Left - all.Left, main.Bounds.Top - all.Top, main.Bounds.Width, main.Bounds.Height),
            (edges.Left, edges.Top, edges.Width, edges.Height));
        var angle = SystemInformation.ScreenOrientation switch
        {
            ScreenOrientation.Angle90 => 90,
            ScreenOrientation.Angle180 => 180,
            ScreenOrientation.Angle270 => 270,
            _ => 0,
        };
        Assert.Equal(angle, read.Value.RotationDeg);
        Assert.Equal(read, MainMonitor.Read());
    }
}
#endif
