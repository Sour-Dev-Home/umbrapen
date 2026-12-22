namespace Umbrapen.Platform;

/// <summary>A paired device as the file has it.</summary>
internal sealed record StoredDevice(byte[] KeyId, byte[] Key, string Name, DateTimeOffset PairedAt)
{
    public const int KeyIdBytes = 16;
    public const int KeyBytes = 32;
}
