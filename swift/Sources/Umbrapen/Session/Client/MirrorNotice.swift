/// What the app is told of mirroring, in the order in which it happened (ADR 0016). Only what the pen session knows: that
/// the user stopped it on the PC shows on the picture connection alone.
public enum MirrorNotice: Sendable, Equatable {
    /// The PC shows its monitor. The app may open one picture connection to this address, in place of any earlier one, with
    /// one `PictureReader`.
    case offered(MirrorOffer, PCAddress)
    /// The pen session of the last offer is gone, or the app called `suspend`. The app wipes the picture and closes its
    /// connection. Within a minute the PC may offer it again. **No `ended` follows when that minute runs out:** `MirrorStops`
    /// hides the Stop button by then.
    case lost
    /// The PC said goodbye, as when it removed this iPad, or the app ended the session. As after `lost`, but the user has
    /// nothing left to stop. When the app's own `Bye` got lost, an offer can still follow.
    case ended
}
