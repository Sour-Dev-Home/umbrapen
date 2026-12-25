using System.Buffers.Binary;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Fuzz;

/// <summary>The outer parts of a message, written from spec-v0 and not with the code under test.</summary>
internal static class Wire
{
    public const int HeaderBytes = 8;

    /// <summary>What fits in a packet of 1,200 bytes with its header (13) and tag (16).</summary>
    public const int MaxInnerBytes = 1200 - 13 - 16;

    private const byte PenFrame = 0x10;
    private const int PenFrameFixedBytes = HeaderBytes + 12;
    private const int SampleBytes = 34;

    /// <summary>
    /// The same bytes with the right version and length, and room for one packet. Without it, every input that grew or
    /// shrank would stop at the length field.
    /// </summary>
    public static byte[] Mended(ReadOnlySpan<byte> message)
    {
        var bytes = new byte[Math.Clamp(message.Length, HeaderBytes, MaxInnerBytes)];
        message[..Math.Min(message.Length, bytes.Length)].CopyTo(bytes);
        bytes[0] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)bytes.Length);
        return bytes;
    }

    /// <summary>
    /// Gives input the time and the view that count now: the agent drops all others, and no fuzzer guesses 8 bytes of
    /// time.
    /// </summary>
    public static byte[] Fresh(byte[] message, ulong nowUs, byte view)
    {
        // ButtonEvent, ToolEvent, WantedView and MirrorSignal begin with their time.
        if (message[1] is 0x12 or 0x14 or 0x15 or 0x42 && message.Length >= HeaderBytes + sizeof(ulong))
            BinaryPrimitives.WriteUInt64LittleEndian(message.AsSpan(HeaderBytes), nowUs);
        if (message[1] != PenFrame || message.Length < PenFrameFixedBytes)
            return message;

        BinaryPrimitives.WriteUInt64LittleEndian(message.AsSpan(HeaderBytes + sizeof(ushort)), nowUs);
        var end = PenFrameFixedBytes + ((message[18] + message[19]) * SampleBytes);
        if (end >= MaxInnerBytes || message.Length < end)
            return message;
        if (message.Length == end)
            Array.Resize(ref message, end + 1);
        message[end] = view;
        return Mended(message);
    }

    public static byte[] Encoded(Message message)
    {
        var bytes = new byte[Codec.MaxMessageBytes];
        return bytes[..Codec.Encode(message, bytes)];
    }
}
