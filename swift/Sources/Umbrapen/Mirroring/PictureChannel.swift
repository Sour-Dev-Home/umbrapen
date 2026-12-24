/// The packets of one picture connection (spec-v0 §5, "Mirroring"), apart from `SecureChannel`: its own keys, its own sizes,
/// and no replay window, because every counter must be exactly the next one. Make only one channel per offer: a second
/// would start its counters again, which breaks the encryption as soon as one counter seals two different contents.
///
/// A class, because a copy would do just that.
final class PictureChannel {
    enum Side {
        case agent, client

        /// The largest packet that this side sends.
        var maxPacketBytes: Int { self == .agent ? 1_000_000 : 1200 }
    }

    private static let packetKind: UInt8 = 0x05
    /// `kind u8, mirroring u32, counter u64`: also the associated data.
    private static let headerBytes = 13
    static let overheadBytes = headerBytes + ProtectedKey.tagBytes

    private let mirroring: UInt32
    private let maxSentBytes: Int
    private let maxReceivedBytes: Int
    private var keys: (send: ProtectedKey, receive: ProtectedKey)?
    private var nextSent: UInt64
    private var nextReceived: UInt64
    private var hasOpened = false

    /// Nil when a key isn't 32 bytes, or when both are the same: the two directions would use the same nonces. Only tests
    /// take the agent's side or pass a first counter.
    init?(_ offer: MirrorOffer, side: Side = .client, firstCounter: UInt64 = 0) {
        let agentKey = ProtectedKey(offer.agentKey.bytes)
        let clientKey = ProtectedKey(offer.clientKey.bytes)
        guard agentKey.hasRightSize, clientKey.hasRightSize, offer.agentKey != offer.clientKey else { return nil }
        mirroring = offer.mirroring
        let isClient = side == .client
        keys = isClient ? (clientKey, agentKey) : (agentKey, clientKey)
        maxSentBytes = side.maxPacketBytes
        maxReceivedBytes = (isClient ? Side.agent : .client).maxPacketBytes
        nextSent = firstCounter
        nextReceived = firstCounter
    }

    /// The `SealedPicture` packet with these bytes inside.
    func seal(_ plaintext: [UInt8]) throws(SealError) -> [UInt8] {
        guard let keys else { throw .closed }
        guard !plaintext.isEmpty, plaintext.count <= maxSentBytes - Self.overheadBytes else { throw .wrongMessageSize }
        // Stopping at the reserved counter also means that it can never wrap to 0.
        guard nextSent != ProtectedKey.reservedCounter else { throw .countersUsedUp }
        let counter = nextSent
        // Before sealing, so that no counter is used again after a failure.
        nextSent += 1
        let header = [Self.packetKind] + mirroring.littleEndianBytes + counter.littleEndianBytes
        guard let sealed = keys.send.seal(plaintext, counter: counter, authenticating: header) else { throw .failed }
        return header + sealed
    }

    /// What is inside the unaltered packet with the next counter; nil for anything else, and the caller then closes the
    /// connection. After a packet was taken, one that isn't ends the channel for good; before that it changes nothing, so a
    /// stranger's connection can't spend the offer.
    func open(_ packet: [UInt8]) -> [UInt8]? {
        guard let plaintext = openNext(packet) else {
            if hasOpened { close() }
            return nil
        }
        hasOpened = true
        nextReceived += 1
        return plaintext
    }

    /// Drops the keys. From then on nothing is sealed or opened.
    func close() {
        keys = nil
    }

    private func openNext(_ packet: [UInt8]) -> [UInt8]? {
        // The size first: nothing is copied or decrypted for a packet over it. At least one byte inside.
        guard let keys, packet.count > Self.overheadBytes, packet.count <= maxReceivedBytes else { return nil }
        let header = Array(packet.prefix(Self.headerBytes))
        // `open` refuses the reserved counter, so that `nextReceived` can't pass it either.
        guard header == [Self.packetKind] + mirroring.littleEndianBytes + nextReceived.littleEndianBytes else {
            return nil
        }
        return keys.receive.open(
            Array(packet.dropFirst(Self.headerBytes)), counter: nextReceived, authenticating: header)
    }
}
