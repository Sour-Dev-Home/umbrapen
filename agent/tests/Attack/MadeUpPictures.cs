using System.Buffers.Binary;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// In place of the screen, which nothing here ever reads: always a new "picture" of bytes that this file makes up, as many
/// as a large JPEG may have. Each says when it was made, on the clock that all containers share.
/// </summary>
/// <param name="agreed">The made-up monitor.</param>
/// <param name="made">Told of each one.</param>
internal sealed class MadeUpPictures(MirrorScope agreed, Action made) : INamedPictureSource
{
    /// <summary>With its padding and its seal, a packet of 128,000 bytes (PictureSizes.cs).</summary>
    private const int Bytes = 100_000;

    // The start of a JPEG and a text that no real picture begins with, then the time.
    private static readonly byte[] Mark = [0xFF, 0xD8, .. "MADE UP "u8];

    private readonly byte[] _bytes = MakeUp();

    public static MirrorScope Monitor { get; } = Whole(new PenRegion(0, 0, 1280, 720));

    public static string WhatItShows => "Made-up bytes, for the attack test.";

    /// <summary>When a picture was made, or null when it isn't one of these.</summary>
    public static long? MadeAt(ReadOnlySpan<byte> jpeg) =>
        jpeg.Length == Bytes && jpeg.StartsWith(Mark) ? BinaryPrimitives.ReadInt64LittleEndian(jpeg[Mark.Length..]) : null;

    public bool Draw(long nowUs, out PictureLoss? loss)
    {
        loss = null;
        return true;
    }

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        made();
        BinaryPrimitives.WriteInt64LittleEndian(_bytes.AsSpan(Mark.Length), Note.NowUs);
        picture = agreed.Header(1, agreed.Area, (ushort)agreed.Area.Width, (ushort)agreed.Area.Height);
        jpeg = _bytes;
        return true;
    }

    public void Clear()
    {
        // Nothing here is worth clearing.
    }

    public void Dispose()
    {
    }

    private static MirrorScope Whole(PenRegion area) => new(new MonitorPlace("made up", area, 0), area);

    private static byte[] MakeUp()
    {
        var bytes = new byte[Bytes];
        new Random(1).NextBytes(bytes);
        Mark.CopyTo(bytes, 0);
        (bytes[^2], bytes[^1]) = (0xFF, 0xD9);
        return bytes;
    }
}
