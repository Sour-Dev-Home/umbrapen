/// Why a message wasn't sealed.
enum SealError: Error, Equatable {
    /// The message has no header, or doesn't fit in one datagram: a mistake in the calling code.
    case wrongMessageSize
    /// Every counter has been used: the session must end.
    case countersUsedUp
    /// The session has ended.
    case closed
    /// The crypto library failed. The counter counts as used.
    case failed
}

/// One encrypted session: seals what this side sends and opens what the other side sent (spec-v0 §5). It owns the
/// counters and the replay window. Make only one channel from a set of keys: a second would start its counters again,
/// which breaks the encryption.
///
/// A class, because a copy would do just that. Not `Sendable`, so the compiler keeps it in one place at a time.
final class SecureChannel {
    let sessionId: UInt32
    private(set) var nextCounter: UInt64
    private var keys: (send: ProtectedKey, receive: ProtectedKey)?
    private var window = ReplayWindow()

    /// Only tests pass a first counter.
    init(sessionId: UInt32, sendKey: ProtectedKey, receiveKey: ProtectedKey, firstCounter: UInt64 = 0) {
        self.sessionId = sessionId
        keys = (sendKey, receiveKey)
        nextCounter = firstCounter
    }

    /// The `Sealed` packet with this message inside.
    func seal(_ message: [UInt8]) throws(SealError) -> [UInt8] {
        guard let keys else { throw .closed }
        guard Datagram.sealedBytes.contains(message.count + Datagram.sealedOverheadBytes) else {
            throw .wrongMessageSize
        }
        // Stopping at the reserved counter also means that it can never wrap to 0.
        guard nextCounter != ProtectedKey.reservedCounter else { throw .countersUsedUp }
        let counter = nextCounter
        // Before sealing, so that no counter is used again after a failure.
        nextCounter += 1
        let header = Datagram.sealedHeader(sessionId: sessionId, counter: counter)
        guard let ciphertext = keys.send.seal(message, counter: counter, authenticating: header) else { throw .failed }
        return header + ciphertext
    }

    /// The message, or nil for anything that isn't a new, unaltered packet of this session.
    func open(_ datagram: [UInt8]) -> [UInt8]? {
        guard let keys, let packet = Datagram.sealed(in: datagram), packet.sessionId == sessionId,
            window.isNew(packet.counter),
            let message = keys.receive.open(packet.ciphertext, counter: packet.counter, authenticating: packet.header)
        else { return nil }
        window.accept(packet.counter)
        return message
    }

    /// Ends the session: the keys are dropped, and nothing is sealed or opened any more.
    func close() {
        keys = nil
    }
}
