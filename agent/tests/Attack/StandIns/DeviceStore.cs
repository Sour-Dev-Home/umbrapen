namespace Umbrapen.Platform;

/// <summary>In place of the product's file of paired iPads, which Windows encrypts. Only what Connection asks of it.</summary>
internal sealed class DeviceStore(Func<IReadOnlyList<PairedDevice>> devices)
{
    public IReadOnlyList<PairedDevice> Devices => devices();
}
