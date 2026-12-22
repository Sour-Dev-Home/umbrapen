namespace Umbrapen.Session.Envelope;

/// <summary>The first byte of every packet.</summary>
internal enum PacketKind
{
    None = 0,
    HandshakeInit = 1,
    HandshakeReply = 2,
    Sealed = 3,
    Refused = 4,

    /// <summary>A packet of the picture connection only (spec-v0 §5, "Mirroring").</summary>
    SealedPicture = 5,
}
