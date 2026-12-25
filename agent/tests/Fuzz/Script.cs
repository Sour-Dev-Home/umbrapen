using System.Buffers.Binary;

namespace Umbrapen.Fuzz;

/// <summary>
/// Reads the fuzzer's input as a list of steps. Past the end everything is 0 or empty, so that every input means
/// something. <see cref="ScriptWriter"/> writes the same layout.
/// </summary>
internal ref struct Script(ReadOnlySpan<byte> input)
{
    private ReadOnlySpan<byte> _rest = input;

    public readonly bool IsOver => _rest.IsEmpty;

    public byte U8() => Take(1) is { IsEmpty: false } field ? field[0] : (byte)0;

    public ulong U64() => BinaryPrimitives.ReadUInt64LittleEndian(Exactly(sizeof(ulong)));

    /// <summary>Always this many bytes: zeros stand for what is missing.</summary>
    public byte[] Exactly(int count)
    {
        var bytes = new byte[count];
        Take(count).CopyTo(bytes);
        return bytes;
    }

    /// <summary>A length in 2 bytes, then the content, cut at the end of the input.</summary>
    public byte[] Bytes() => Take(BinaryPrimitives.ReadUInt16LittleEndian(Exactly(sizeof(ushort)))).ToArray();

    private ReadOnlySpan<byte> Take(int count)
    {
        var field = _rest[..Math.Min(count, _rest.Length)];
        _rest = _rest[field.Length..];
        return field;
    }
}
