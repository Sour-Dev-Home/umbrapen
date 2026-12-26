using System.Drawing;
using System.IO;

namespace Umbrapen.App.Tests;

/// <summary>
/// The program's icon and the one near the clock, as pictures in memory. No icon is put on the screen. That the files
/// show what agent/icons/make_icons.py describes is checked by the script itself.
/// </summary>
public sealed class IconTests
{
    // At 100, 125, 150, 175, 200, 225, 250, 300 and 350 %.
    private static readonly int[] TraySizes = [16, 20, 24, 28, 32, 36, 40, 48, 56];

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(40)]
    [InlineData(48)]
    [InlineData(64)]
    [InlineData(256)]
    public void The_program_carries_its_icon_in_this_size(int size)
    {
        using var carried = Icon.ExtractIcon(Path.ChangeExtension(typeof(App).Assembly.Location, ".exe"), 0, size);
        using var file = typeof(IconTests).Assembly.GetManifestResourceStream("umbrapen.ico")!;
        using var drawn = size == 256 ? LargestIn(file) : PictureIn(file, size);

        Assert.NotNull(carried);
        Assert.Equal(new Size(size, size), drawn.Size);
        Assert.Equal(PixelsOf(drawn), PixelsOf(carried));
    }

    private static Bitmap PictureIn(Stream file, int size)
    {
        using var icon = new Icon(file, size, size);
        return icon.ToBitmap();
    }

    /// <summary>The last picture, a PNG. .NET's Icon never finds it, because an .ico writes 256 as 0.</summary>
    private static Bitmap LargestIn(Stream file)
    {
        using var reader = new BinaryReader(file);
        file.Position = 4;
        var count = reader.ReadUInt16();
        file.Position = 6 + (16 * count) - 4;
        file.Position = reader.ReadUInt32();
        using var png = new MemoryStream(reader.ReadBytes((int)(file.Length - file.Position)));
        using var picture = new Bitmap(png);
        // Without the stream that it came from.
        return picture.Clone(new Rectangle(default, picture.Size), picture.PixelFormat);
    }

    [Theory]
    [InlineData(0, 16)]
    [InlineData(100, 16)]
    [InlineData(125, 20)]
    [InlineData(150, 24)]
    [InlineData(175, 28)]
    [InlineData(200, 32)]
    [InlineData(300, 48)]
    [InlineData(350, 56)]
    public void The_tray_icon_has_the_size_of_Windows_scaling(int percent, int size)
    {
        Assert.Equal(size, TrayPicture.SizeAt(percent));
        foreach (var state in Enum.GetValues<TrayState>())
        {
            using var icon = TrayPicture.Load(state, size);
            Assert.Equal(new Size(size, size), icon.Size);
        }
    }

    /// <summary>
    /// Threat 12: also for somebody who sees no colours. In shades of grey, an eighth of the pixels must be much
    /// lighter or darker in any other state.
    /// </summary>
    [Fact]
    public void The_states_differ_without_their_colours()
    {
        const double Much = 50;
        foreach (var size in TraySizes)
        {
            var greys = Enum.GetValues<TrayState>().ToDictionary(state => state, state => GreysOf(state, size));
            foreach (var (one, other) in new[]
            {
                (TrayState.Waiting, TrayState.Connected), (TrayState.Waiting, TrayState.Paused),
                (TrayState.Connected, TrayState.Paused),
            })
            {
                var differing = greys[one].Zip(greys[other]).Count(pair => Math.Abs(pair.First - pair.Second) >= Much);
                Assert.True(
                    differing * 8 >= size * size, $"{one} and {other} at {size}: {differing} of {size * size} pixels");
            }
        }
    }

    [Fact]
    public void A_new_picture_is_shown_only_for_a_new_state_or_size_and_the_old_one_goes_after_it()
    {
        var shown = new List<Icon>();
        using var picture = new TrayPicture(icon =>
        {
            // The one before is still whole while Windows gets the new one.
            if (shown.Count > 0)
                Assert.NotEqual(0, shown[^1].Handle);
            shown.Add(icon);
        });

        picture.Show(TrayState.Waiting, 16);
        picture.Show(TrayState.Waiting, 16);
        Assert.Single(shown);
        picture.Show(TrayState.Connected, 16);
        picture.Show(TrayState.Connected, 24);

        Assert.Equal(3, shown.Count);
        Assert.Equal(new Size(24, 24), shown[2].Size);
        Assert.Throws<ObjectDisposedException>(() => shown[0].Handle);
        Assert.Throws<ObjectDisposedException>(() => shown[1].Handle);
        Assert.NotEqual(0, shown[2].Handle);

        picture.Dispose();
        picture.Show(TrayState.Paused, 16);
        Assert.Equal(3, shown.Count);
        Assert.Throws<ObjectDisposedException>(() => shown[2].Handle);
    }

    private static List<double> GreysOf(TrayState state, int size)
    {
        using var icon = TrayPicture.Load(state, size);
        // The see-through corners are the same in all of them.
        return [.. PixelsOf(icon).Select(Color.FromArgb).Select(c => (0.299 * c.R) + (0.587 * c.G) + (0.114 * c.B))];
    }

    private static List<int> PixelsOf(Icon icon)
    {
        using var picture = icon.ToBitmap();
        return PixelsOf(picture);
    }

    private static List<int> PixelsOf(Bitmap picture) =>
    [
        .. from y in Enumerable.Range(0, picture.Height)
           from x in Enumerable.Range(0, picture.Width)
           select picture.GetPixel(x, y).ToArgb(),
    ];
}
