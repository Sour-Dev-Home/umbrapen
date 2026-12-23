/// The first byte of every packet of the pen connection. 0x05 belongs to the picture connection (spec-v0 §5).
enum PacketKind: UInt8 {
    case handshakeInit = 0x01
    case handshakeReply = 0x02
    case sealed = 0x03
    case refused = 0x04
}

/// Why the agent refused a handshake. A hint for the user: it isn't authenticated.
enum RefusalReason: UInt8 {
    case updateRequired = 1
    case codeAlreadyUsed = 2
}

/// A `Sealed` packet, not opened yet.
struct SealedPacket {
    var sessionId: UInt32
    var counter: UInt64
    /// Every byte before the ciphertext: the associated data.
    var header: [UInt8]
    var ciphertext: [UInt8]
}

/// The outer layout of the packets (spec-v0 §5). Everything read here is still unauthenticated.
enum Datagram {
    static let suite1: UInt8 = 1
    private static let replyBytes = 69
    private static let refusedBytes = 18
    private static let sealedHeaderBytes = 13
    /// What a `Sealed` packet adds to the message inside.
    static let sealedOverheadBytes = sealedHeaderBytes + ProtectedKey.tagBytes
    /// From one message without a body to what fits in one datagram.
    static let sealedBytes = sealedOverheadBytes + WireFormat.headerBytes...1200

    /// What both sides mix into the handshake, so that changing the suite or key id breaks it.
    static func prologue(keyId: [UInt8]) -> [UInt8] {
        Array("umbrapen-v0".utf8) + [suite1] + keyId
    }

    static func handshakeInit(keyId: [UInt8], noiseMessage: [UInt8]) -> [UInt8] {
        [PacketKind.handshakeInit.rawValue, suite1] + keyId + noiseMessage
    }

    static func sealedHeader(sessionId: UInt32, counter: UInt64) -> [UInt8] {
        [PacketKind.sealed.rawValue] + sessionId.littleEndianBytes + counter.littleEndianBytes
    }

    /// The second Noise message, when this is a `HandshakeReply` for the key id.
    static func reply(in datagram: [UInt8], for keyId: [UInt8]) -> [UInt8]? {
        content(of: datagram, kind: .handshakeReply, size: replyBytes, keyId: keyId)
    }

    /// The reason, when this is a `Refused` for the key id with a reason we know.
    static func refusal(in datagram: [UInt8], for keyId: [UInt8]) -> RefusalReason? {
        content(of: datagram, kind: .refused, size: refusedBytes, keyId: keyId)?.first
            .flatMap(RefusalReason.init(rawValue:))
    }

    static func sealed(in datagram: [UInt8]) -> SealedPacket? {
        guard sealedBytes.contains(datagram.count), datagram.first == PacketKind.sealed.rawValue else { return nil }
        var reader = BodyReader(Array(datagram.dropFirst()))
        return SealedPacket(
            sessionId: reader.integer(), counter: reader.integer(), header: Array(datagram.prefix(sealedHeaderBytes)),
            ciphertext: Array(datagram.dropFirst(sealedHeaderBytes)))
    }

    /// What follows the key id.
    private static func content(of datagram: [UInt8], kind: PacketKind, size: Int, keyId: [UInt8]) -> [UInt8]? {
        guard datagram.count == size, datagram.starts(with: [kind.rawValue] + keyId) else { return nil }
        return Array(datagram.dropFirst(1 + keyId.count))
    }
}

extension FixedWidthInteger {
    var littleEndianBytes: [UInt8] {
        withUnsafeBytes(of: littleEndian) { Array($0) }
    }
}
