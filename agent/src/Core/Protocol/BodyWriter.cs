using System.Buffers.Binary;

namespace Umbrapen.Core.Protocol;

/// <summary>Writes little-endian fields. The caller has already checked that they fit.</summary>
internal ref struct BodyWriter(Span<byte> destination)
{
    // spec-v0 §3: every encoder writes NaN the same way. float.NaN itself has other bits (0xFFC00000).
    private const uint WireNaN = 0x7FC0_0000;

    private Span<byte> _rest = destination;

    public void U8(byte value) => Next(sizeof(byte))[0] = value;

    public void U16(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Next(sizeof(ushort)), value);

    public void U32(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Next(sizeof(uint)), value);

    public void U64(ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Next(sizeof(ulong)), value);

    public void I32(int value) => U32(unchecked((uint)value));

    public void F32(float value) => U32(float.IsNaN(value) ? WireNaN : BitConverter.SingleToUInt32Bits(value));

    public void Bytes(ReadOnlySpan<byte> value) => value.CopyTo(Next(value.Length));

    private Span<byte> Next(int count)
    {
        var field = _rest[..count];
        _rest = _rest[count..];
        return field;
    }
}
