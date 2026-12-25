using System.Buffers.Binary;
using System.Text;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Fuzz;

/// <summary>The message decoder and encoder (spec-v0 §3).</summary>
internal static class MessageTarget
{
    // The bytes that every encoder writes for NaN.
    private const uint WireNaN = 0x7FC0_0000;

    public static void Run(ReadOnlySpan<byte> input)
    {
        Check(input);
        Check(Wire.Mended(input));
    }

    private static void Check(ReadOnlySpan<byte> source)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var isRead = Codec.TryDecode(source, out var message, out var error);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // As in RandomBodyTests: a claimed count or length never decides how much memory is reserved.
        Assert.True(allocated <= 8_192 + (3 * source.Length), $"{source.Length} bytes reserved {allocated}");
        Assert.Equal(isRead, message is not null, "Read without a message, or the other way round");
        Assert.Equal(isRead, error == DecodeError.None, "Read with an error, or refused without");
        var header = source.Length < Wire.HeaderBytes ? DecodeError.TooShort
            : source[0] != 0 ? DecodeError.BadVersion
            : BinaryPrimitives.ReadUInt16LittleEndian(source[2..]) != source.Length ? DecodeError.LengthMismatch
            : DecodeError.None;
        if (header != DecodeError.None)
            Assert.Equal(header, error, "The first rule that is broken counts");
        else
            Assert.False(error is DecodeError.TooShort or DecodeError.BadVersion or DecodeError.LengthMismatch);
        if (message is null)
            return;

        CheckLimits(message);
        if (message is Message.PenFrame frame)
        {
            // The one optional field: 20 bytes, the samples of 34, then perhaps the view.
            var end = 20 + ((frame.Real.Length + frame.Predicted.Length) * 34);
            Assert.Equal(source.Length > end ? source[end] : (byte)0, frame.View, "View");
        }

        var encoded = Wire.Encoded(message);
        AssertSame(source, encoded);
        Assert.True(Codec.TryDecode(encoded, out var again, out _), "What was read and written can't be read");
        Assert.Bytes(encoded, Wire.Encoded(again), "Written differently the second time");
    }

    /// <summary>The ranges of spec-v0 §2 and §3 that later code relies on.</summary>
    private static void CheckLimits(Message message)
    {
        switch (message)
        {
            case Message.PenFrame frame:
                Assert.True(!frame.Real.IsEmpty && frame.Real.Length + frame.Predicted.Length <= 32, "Sample count");
                foreach (var sample in frame.Real.Span)
                    CheckLimits(sample);
                foreach (var sample in frame.Predicted.Span)
                    CheckLimits(sample);
                break;
            case Message.DeviceName name:
                Assert.True(Encoding.UTF8.GetByteCount(name.Name) is > 0 and <= 64, "Name length");
                break;
            case Message.WantedView view:
                Assert.True(float.IsFinite(view.Left) && float.IsFinite(view.Top) && float.IsFinite(view.Size), "View");
                break;
            case Message.Hello hello:
                Assert.True(
                    float.IsFinite(hello.SurfaceWidthPt) && hello.SurfaceWidthPt > 0
                    && float.IsFinite(hello.SurfaceHeightPt) && hello.SurfaceHeightPt > 0,
                    "Surface");
                break;
        }
    }

    private static void CheckLimits(in PenSample sample)
    {
        Assert.True(sample.X is >= 0 and <= 1 && sample.Y is >= 0 and <= 1, "Place");
        Assert.True(sample.Pressure01 is >= 0 and <= 1, "Pressure");
        Assert.True(sample.AltitudeRad is float.NaN or (>= 0 and <= MathF.PI / 2), "Altitude");
        Assert.True(sample.AzimuthRad is float.NaN or (>= 0 and <= MathF.Tau), "Azimuth");
        Assert.True(sample.HoverZ01 is float.NaN or (>= 0 and <= 1), "Hover");
        Assert.True(sample.Phase <= PenPhase.Leave, "Phase");
    }

    /// <summary>
    /// Decoded and encoded again, a message is the same bytes, except for what a decoder must ignore: bytes that a newer
    /// minor version appended, with the length that counts them, and which NaN it was.
    /// </summary>
    private static void AssertSame(ReadOnlySpan<byte> source, ReadOnlySpan<byte> encoded)
    {
        Assert.True(encoded.Length <= source.Length, "Longer than what was read");
        for (var i = 0; i < encoded.Length; i++)
        {
            var isLength = i is 2 or 3 && encoded.Length < source.Length;
            if (source[i] != encoded[i] && !isLength && !IsInNaN(source, encoded, i))
                Assert.Bytes(source, encoded, $"Byte {i} was read as another value");
        }
    }

    private static bool IsInNaN(ReadOnlySpan<byte> source, ReadOnlySpan<byte> encoded, int at)
    {
        for (var start = Math.Max(Wire.HeaderBytes, at - 3); start <= at && start + 4 <= encoded.Length; start++)
        {
            if (float.IsNaN(BinaryPrimitives.ReadSingleLittleEndian(source[start..]))
                && BinaryPrimitives.ReadUInt32LittleEndian(encoded[start..]) == WireNaN)
            {
                return true;
            }
        }

        return false;
    }
}
