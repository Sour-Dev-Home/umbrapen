using System.Windows.Controls;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>Keeps the dot of the pressure curve at how hard the Pencil presses, only while a page is shown.</summary>
internal static class LivePressing
{
    // About every second picture of a 60 Hz screen.
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(33);

    /// <param name="page">One whose data is the <see cref="WindowModel"/>.</param>
    public static void Follow(UserControl page)
    {
        var timer = new DispatcherTimer { Interval = Period };
        timer.Tick += (_, _) => Look();
        page.IsVisibleChanged += (_, _) =>
        {
            timer.IsEnabled = page.IsVisible;
            // At once, because a dot from before the page was hidden is old.
            if (page.IsVisible)
                Look();
        };

        void Look() => ((WindowModel)page.DataContext).Pen.RefreshPressing();
    }
}
