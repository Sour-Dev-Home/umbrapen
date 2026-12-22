namespace Umbrapen.Session.Envelope;

/// <summary>Why the agent refused a handshake. A hint for the user: it isn't authenticated.</summary>
internal enum RefusalReason
{
    None = 0,
    UpdateRequired = 1,
    CodeAlreadyUsed = 2,
}
