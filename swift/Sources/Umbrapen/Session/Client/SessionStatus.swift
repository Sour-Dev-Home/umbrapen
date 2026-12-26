/// What the app tells the user. After the first group the session goes on by itself; after the second it has stopped.
public enum SessionStatus: Sendable, Equatable {
    // Going on.
    case connecting
    /// The PC asks its user whether to allow this iPad.
    case waitingForApproval
    case connected
    /// The connection broke off. It is tried again.
    case lost
    /// Several tries got no answer. They go on: the PC may be off, have its port closed or have another address.
    case unreachable
    /// Another device has the pen.
    case busy
    case paused
    /// Umbrapen quit on the PC, and may be started again.
    case backSoon
    /// The PC closed the connection. It is tried again at times.
    case ended
    /// Something with the stored key answered, but the PC didn't say that it listens at this address. It is tried again.
    /// Either the PC's program is too old, or a device in between passes everything on. No question about pairing: the PC
    /// knows this iPad.
    case addressNotConfirmed

    // Going on or stopped. Both are hints: whoever sends them hasn't proven to be the PC.
    case updateRequired
    /// Another device used the code. While the PC asks, the user must choose Deny there.
    case codeAlreadyUsed

    // Stopped. The stored pairing, if there is one, is as it was before.
    /// The PC said no, or its code is too old.
    case refused
    /// Pairing got no answer.
    case noAnswer
    /// The iPad couldn't store its key, so it isn't paired. The PC sends the key again for a few seconds, and each time it is
    /// tried again: this can still become `connecting` by itself.
    case keyNotStored
    /// The stored key can't be read now. It is still there.
    case keyNotReadable
    /// A key was removed or refused but couldn't be deleted. That is tried again every second; then comes what happened, such
    /// as `removed`, `notPaired` or `refused`, or `connecting` when the PC removed one key and another is left. If the user
    /// left in between and another is left, this stays on show even once the key is gone, until the next `connect`.
    /// **When the app is closed before that, its next start uses the key again.**
    case keyNotDeleted
    /// The PC removed this iPad: its key is gone, and no other one is left.
    case removed
    /// There is no stored pairing.
    case notPaired
    /// The user scanned a code while a pairing is stored, and what is at the code's address gave the stored key no answer.
    /// `ClientSession.pairWithScannedCode` is the yes, `connect` the no. **It can be a stranger's code:** a yes gives that
    /// device the strokes, and the stored pairing goes.
    ///
    /// `needsUpdate`: something there said that this app and the PC's program don't fit together, so Umbrapen may need an
    /// update. A hint like `updateRequired`: anybody can send it, so it may add words to the question and decide nothing.
    case asksToPairAgain(needsUpdate: Bool)
    /// The yes came after the code's 2 minutes.
    case codeExpired
    /// The code's address or port isn't that of a PC in a home network. Nothing was sent there.
    case codeNotFromHome
    /// The same of the stored address. The key is kept: the iPad is still paired, and a scan gives it the new address.
    case scanNeeded
}
