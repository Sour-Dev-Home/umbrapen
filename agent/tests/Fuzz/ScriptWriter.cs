using System.Buffers.Binary;

namespace Umbrapen.Fuzz;

/// <summary>Writes starting inputs in the layout that <see cref="Script"/> reads.</summary>
internal sealed class ScriptWriter
{
    private readonly List<byte> _bytes = [];

    public ScriptWriter Raw(params ReadOnlySpan<byte> bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    public ScriptWriter Bytes(ReadOnlySpan<byte> bytes)
    {
        Span<byte> length = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(length, (ushort)bytes.Length);
        return Raw(length).Raw(bytes);
    }

    public byte[] ToArray() => [.. _bytes];
}
