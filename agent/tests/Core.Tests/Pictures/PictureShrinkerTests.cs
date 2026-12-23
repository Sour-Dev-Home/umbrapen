#if DEBUG
using System.Runtime.InteropServices;
using Umbrapen.Core.Pictures;

namespace Umbrapen.Core.Tests.Pictures;

/// <summary>A picture that may not be larger than the wire allows. Pixels are 0xAARRGGBB.</summary>
public sealed class PictureShrinkerTests
{
    [Theory]
    [InlineData(1920, 1080, 1920, 1080)]
    [InlineData(800, 600, 800, 600)] // Never larger.
    [InlineData(2560, 1440, 1920, 1080)]
    [InlineData(1440, 2560, 1080, 1920)]
    [InlineData(3840, 1, 1920, 1)] // Never nothing.
    [InlineData(1921, 1081, 1920, 1080)]
    public void The_longer_side_is_at_most_the_limit(int width, int height, int expectedWidth, int expectedHeight)
    {
        var shrinker = new PictureShrinker(width, height, 1920);

        Assert.Equal((expectedWidth, expectedHeight), (shrinker.Width, shrinker.Height));
    }

    [Fact]
    public void A_picture_that_fits_is_copied_without_what_lies_between_its_rows()
    {
        var shrinker = new PictureShrinker(2, 2, 1920);
        uint[] source = [1, 2, 99, 3, 4];

        var (isNew, pixels) = Write(shrinker, source, 3, 4);

        Assert.True(isNew);
        Assert.Equal([1, 2, 3, 4], pixels);
    }

    [Fact]
    public void Every_pixel_counts_as_far_as_it_is_covered()
    {
        // Three columns on two: each new one is one whole old one and half of the middle.
        var shrinker = new PictureShrinker(3, 1, 2);
        uint[] source = [0xFF00_0000, 0xFF00_00FF, 0xFF00_FF00];

        var (_, pixels) = Write(shrinker, source, 3, 2);

        Assert.Equal((0, 0, 85), Rgb(pixels[0]));
        Assert.Equal((0, 170, 85), Rgb(pixels[1]));
    }

    [Theory]
    [InlineData(5, 7, 4)]
    [InlineData(2560, 1440, 1920)]
    [InlineData(5120, 100, 1920)]
    [InlineData(33, 3000, 1920)]
    public void One_colour_stays_exactly_that_colour(int width, int height, int maxSide)
    {
        var shrinker = new PictureShrinker(width, height, maxSide);
        foreach (var colour in new[] { 0xFFFF_FFFF, 0xFF00_0000, 0xFF10_2040 })
        {
            var source = new uint[width * height];
            Array.Fill(source, colour);

            var (_, pixels) = Write(shrinker, source, width, shrinker.Width * shrinker.Height);

            Assert.All(pixels.Distinct(), pixel => Assert.Equal(colour, pixel));
        }
    }

    [Theory]
    [InlineData(4, 4)]
    [InlineData(8, 4)] // Shrunk.
    public void It_says_whether_the_picture_changed(int width, int maxSide)
    {
        var shrinker = new PictureShrinker(width, width, maxSide);
        var source = new uint[width * width];
        var destination = new uint[shrinker.Width * shrinker.Height];
        Array.Fill(source, 0xFF80_8080);

        Assert.True(Write());
        Assert.False(Write());
        source[^1] = 0xFF00_0000;
        Assert.True(Write());
        Assert.False(Write());

        bool Write() => shrinker.Write(
            MemoryMarshal.AsBytes<uint>(source), width * 4, MemoryMarshal.AsBytes(destination.AsSpan()),
            shrinker.Width * 4);
    }

    [Theory]
    [InlineData(4, 4)] // As it is.
    [InlineData(8, 4)] // Shrunk.
    public void What_lies_between_the_new_rows_stays(int width, int maxSide)
    {
        var shrinker = new PictureShrinker(width, width, maxSide);
        var source = new uint[width * width];
        Array.Fill(source, 0xFF80_8080);
        var destination = new uint[(3 * 6) + 6 + 4];
        Array.Fill(destination, 7u);

        shrinker.Write(MemoryMarshal.AsBytes<uint>(source), width * 4, MemoryMarshal.AsBytes(destination.AsSpan()), 6 * 4);

        for (var i = 0; i < destination.Length; i++)
            Assert.Equal(i / 6 < 4 && i % 6 < 4 ? 0xFF80_8080 : 7u, destination[i]);
    }

    [Fact]
    public void Its_last_rows_can_be_cleared()
    {
        var shrinker = new PictureShrinker(8, 8, 4);
        var source = new uint[64];
        Array.Fill(source, 0xFF80_8080);
        _ = Write(shrinker, source, 8, 16);
        Assert.False(shrinker.IsClear);

        shrinker.Clear();

        Assert.True(shrinker.IsClear);
    }

    private static (bool IsNew, uint[] Pixels) Write(PictureShrinker shrinker, uint[] source, int stride, int count)
    {
        var pixels = new uint[count];
        var isNew = shrinker.Write(
            MemoryMarshal.AsBytes<uint>(source), stride * 4, MemoryMarshal.AsBytes(pixels.AsSpan()), shrinker.Width * 4);
        return (isNew, pixels);
    }

    private static (int R, int G, int B) Rgb(uint pixel) => ((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel);
}
#endif
