namespace Umbrapen.Platform;

/// <summary>A paired device, for showing to the user.</summary>
/// <param name="KeyId">What the device calls its key.</param>
/// <param name="Name">The name the device gave itself.</param>
/// <param name="PairedAt">When it was paired.</param>
public sealed record PairedDevice(ReadOnlyMemory<byte> KeyId, string Name, DateTimeOffset PairedAt);
