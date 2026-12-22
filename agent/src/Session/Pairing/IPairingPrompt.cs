namespace Umbrapen.Session.Pairing;

/// <summary>
/// The "Allow this device?" question on the PC (spec-v0 §5, "Pairing"). The server calls it while holding its lock, so
/// both methods hand their work to the window's own thread, return at once and never throw.
/// </summary>
internal interface IPairingPrompt
{
    /// <summary>Asks the user. The answer goes to the server with the same request.</summary>
    void Ask(PairingRequest request);

    /// <summary>Takes the question away: it was answered, or the device is gone. An answer no longer counts.</summary>
    void Close(PairingRequest request);
}
