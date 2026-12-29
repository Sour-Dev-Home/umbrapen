namespace Umbrapen.App;

/// <summary>A paired device in the window's list.</summary>
/// <param name="KeyId">What the device calls its key.</param>
/// <param name="OwnName">The name the device gave itself.</param>
/// <param name="Number">"(2)" and so on, when an earlier device already has that name, or nothing.</param>
/// <param name="Name">Both together.</param>
/// <param name="Detail">"Connected", or when it was paired.</param>
internal sealed record DeviceRow(
    ReadOnlyMemory<byte> KeyId, string OwnName, string Number, string Name, string Detail);
