namespace Umbrapen.Session.Pairing;

/// <summary>
/// One question to the user: may this device draw? A class, because the answer must be for this very request and not
/// for a later one with the same name.
/// </summary>
internal sealed class PairingRequest(string deviceName)
{
    /// <summary>The device's own name, cleaned for showing. Anyone can choose any name.</summary>
    public string DeviceName { get; } = deviceName;
}
