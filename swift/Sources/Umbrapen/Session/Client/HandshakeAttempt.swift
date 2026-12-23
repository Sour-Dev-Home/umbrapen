/// One try at a handshake: the same `HandshakeInit` every 250 ms for up to 5 s (spec-v0 §5, "Handshakes under attack").
struct HandshakeAttempt {
    private static let resendEvery = Duration.milliseconds(250)
    private static let giveUpAfter = Duration.seconds(5)
    /// The first packet and eight more are 2 s apart: long enough for a reply.
    private static let packetsBeforeSilent = 9

    /// True with the QR code's secret, false with the device key.
    let isPairing: Bool
    /// What a `Refused` said. It isn't authenticated, so only the status uses it.
    private(set) var hint: RefusalReason?
    /// True once a connection opened during this try.
    private(set) var hasReachedPC = false
    /// On the newest connection, while it was open. A count, because the clock also goes on while the iPad sleeps.
    private var packetsSent = 0
    private let handshake: Handshake
    private let until: Duration
    private var nextSend: Duration

    init(keys: PairingKeys, isPairing: Bool, ephemeral: EphemeralKey, now: Duration) throws(HandshakeError) {
        handshake = try Handshake(keys: keys, ephemeral: ephemeral)
        self.isPairing = isPairing
        until = now + Self.giveUpAfter
        nextSend = now
    }

    func isOver(_ now: Duration) -> Bool { now >= until }

    /// The packet, when it is time to send it.
    mutating func due(_ now: Duration) -> [UInt8]? {
        guard now >= nextSend else { return nil }
        nextSend = now + Self.resendEvery
        return handshake.packet
    }

    /// A connection opened: the packet doesn't wait for its turn.
    mutating func opened(_ now: Duration) {
        hasReachedPC = true
        packetsSent = 0
        nextSend = now
    }

    /// The packet went out on an open connection.
    mutating func sent() {
        packetsSent += 1
    }

    /// True when this try, now over, was sent long enough and got nothing at all.
    var wasSilent: Bool { packetsSent >= Self.packetsBeforeSilent && hint == nil }

    /// The channel, when this is the PC's true reply.
    mutating func receive(_ datagram: [UInt8]) -> SecureChannel? {
        switch handshake.refusal(datagram) {
        case .updateRequired: hint = .updateRequired
        // The PC says this of codes alone.
        case .codeAlreadyUsed where isPairing: hint = .codeAlreadyUsed
        default: break
        }
        return handshake.accept(datagram)
    }
}
