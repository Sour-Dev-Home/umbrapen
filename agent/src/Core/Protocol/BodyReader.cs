using System.Buffers.Binary;

namespace Umbrapen.Core.Protocol;

/// <summary>Reads little-endian fields. Past the end it returns zeros and sets <see cref="Truncated"/>.</summary>
internal ref struct BodyReader(ReadOnlySpan<byte> body)
{
    private ReadOnlySpan<byte> _rest = body;

    public bool Truncated { get; private set; }

    public readonly int Remaining => _rest.Length;

    public byte U8() => Take(sizeof(byte)) is { IsEmpty: false } field ? field[0] : (byte)0;

    public ushort U16() =>
        Take(sizeof(ushort)) is { IsEmpty: false } field ? BinaryPrimitives.ReadUInt16LittleEndian(field) : (ushort)0;

    public uint U32() =>
        Take(sizeof(uint)) is { IsEmpty: false } field ? BinaryPrimitives.ReadUInt32LittleEndian(field) : 0;

    public ulong U64() =>
        Take(sizeof(ulong)) is { IsEmpty: false } field ? BinaryPrimitives.ReadUInt64LittleEndian(field) : 0;

    public int I32() => unchecked((int)U32());

    public float F32() => BitConverter.UInt32BitsToSingle(U32());

    /// <summary>The next <paramref name="count"/> bytes, or none when fewer are left.</summary>
    public ReadOnlySpan<byte> Take(int count)
    {
        if (count > _rest.Length)
        {
            Truncated = true;
            _rest = default;
            return default;
        }

        var field = _rest[..count];
        _rest = _rest[count..];
        return field;
    }
}
