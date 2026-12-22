using System.Diagnostics.CodeAnalysis;

namespace Umbrapen.Core.Protocol;

/// <summary>Turns bytes into messages and back (spec-v0 §3).</summary>
public static class Codec
{
    /// <summary>The most samples in one pen frame, so that a sealed frame fits in one datagram.</summary>
    public const int MaxSamples = 32;

    /// <summary>
    /// The largest message an encoder writes: a pen frame with <see cref="MaxSamples"/> samples and a view number.
    /// </summary>
    public const int MaxMessageBytes =
        WireFormat.HeaderBytes + WireFormat.PenFrameFixedBytes + (MaxSamples * WireFormat.SampleBytes) + 1;

    /// <summary>
    /// Reads exactly one message. Never throws, whatever the bytes; on failure <paramref name="error"/> says why.
    /// </summary>
    public static bool TryDecode(
        ReadOnlySpan<byte> source, [NotNullWhen(true)] out Message? message, out DecodeError error) =>
        MessageDecoder.TryDecode(source, out message, out error);

    /// <summary>
    /// Writes one message and returns its size. It checks sizes, counts and time offsets, but not field values: the
    /// receiver rejects those.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The buffer is too small, or the message breaks a size limit of the format: a mistake in the calling code.
    /// </exception>
    public static int Encode(Message message, Span<byte> destination) => MessageEncoder.Encode(message, destination);
}
