using Umbrapen.App;

namespace Umbrapen.Leak.Tests;

/// <summary>The pictures of the icon near the clock. No icon is put on the screen.</summary>
public sealed class TrayLeakTests
{
    [Fact]
    public void States_and_sizes_that_change_leave_nothing_behind()
    {
        using var growth = new Growth(bytesEach: 500, nativeBytesEach: 20_000);
        using var picture = new TrayPicture(icon => growth.Watch(icon));

        growth.AssertNone(few: 50, _ =>
        {
            foreach (var state in Enum.GetValues<TrayState>())
            {
                picture.Show(state, 16);
                picture.Show(state, 32);
            }
        });
    }
}
