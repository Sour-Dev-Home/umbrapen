using System.Diagnostics.CodeAnalysis;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The keys of the paired devices. The server calls it while holding its lock, for packets from anyone, so it answers
/// from memory, never throws, and never calls the server while it holds a lock of its own.
/// </summary>
internal interface IDeviceKeys
{
    /// <summary>Gives a copy of the 32-byte key, which the server erases after use.</summary>
    bool TryGetKey(ReadOnlySpan<byte> keyId, [NotNullWhen(true)] out byte[]? key);

    /// <summary>
    /// Saves a device that has just been paired, completely or not at all; false when that failed. It copies the key,
    /// because the server erases its own.
    /// </summary>
    bool TryAdd(byte[] keyId, byte[] key, string deviceName);
}
