namespace Umbrapen.App;

/// <summary>A paired device in the window's list.</summary>
/// <param name="KeyId">What the device calls its key.</param>
/// <param name="Name">The name the device gave itself.</param>
/// <param name="Detail">"Connected", or when it was paired.</param>
internal sealed record DeviceRow(ReadOnlyMemory<byte> KeyId, string Name, string Detail);
