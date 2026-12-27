#if DEBUG
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;

namespace Umbrapen.Session.Tests.Envelope;

/// <summary>The 19 sizes of a sealed packet to a client that takes tiles (spec-v0 §5, "Sizes"), with the real seal.</summary>
public sealed class PictureSizesTests
{
    private static readonly int[] Sizes =
        [8_000, 16_000, 32_000, 64_000, .. Enumerable.Range(2, 14).Select(i => i * 64_000), 1_000_000];

    [Fact]
    public void Sealing_adds_what_the_sizes_count_with()
    {
        Assert.Equal(19, Sizes.Length);
        Assert.Equal(PictureChannel.OverheadBytes, PictureSizes.SealBytes);
        Assert.Equal(PictureCodec.MaxBytes, PictureSizes.Padded(PictureCodec.MaxBytes));
    }

    [Fact]
    public void Each_size_is_filled_to_the_last_byte_and_one_more_takes_the_next()
    {
        using var channel = PictureChannel.ForAgent(1, new byte[32], [.. Enumerable.Repeat((byte)1, 32)]);
        var packet = new byte[PictureChannel.MaxFromAgentBytes];
        for (var i = 0; i < Sizes.Length; i++)
        {
            var full = Sizes[i] - PictureChannel.OverheadBytes;
            Assert.Equal(Sizes[i], Sealed(full - 1));
            Assert.Equal(Sizes[i], Sealed(full));
            if (i + 1 < Sizes.Length)
                Assert.Equal(Sizes[i + 1], Sealed(full + 1));
        }

        Assert.Equal(Sizes[0], Sealed(1));
        // There is no size for more.
        Assert.Throws<ArgumentOutOfRangeException>(() => PictureSizes.Padded(PictureCodec.MaxBytes + 1));

        int Sealed(int content)
        {
            Assert.True(channel.TrySeal(new byte[PictureSizes.Padded(content)], packet, out var length));
            return length;
        }
    }

    [Fact]
    public void The_largest_JPEG_just_fills_the_largest_packet()
    {
        var picture = new PictureHeader(1, 64, 48, 0, 0, 1, 1, 1, 4);
        var inside = new byte[PictureCodec.MaxBytes];

        Assert.Equal(PictureCodec.MaxBytes, Encode(PictureSizes.MaxJpegBytes));
        Assert.ThrowsAny<ArgumentException>(() => Encode(PictureSizes.MaxJpegBytes + 1));

        int Encode(int jpeg) => PictureCodec.EncodePadded(
            picture, new byte[jpeg], PictureSizes.Padded(PictureCodec.CanvasHeaderBytes + jpeg), inside);
    }
}
#endif
