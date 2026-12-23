/// The client's end of one session, whatever it is for: messages in and out, pings and the idle limit (spec-v0 §5,
/// "Session lifetime"). The twins are web/src/session/link.ts and agent/src/Session/Sessions/SessionLink.cs.
final class SessionLink {
    private static let maxSilence = Duration.seconds(3)

    /// True once a valid packet of the PC has come.
    private(set) var hasHeard = false
    private let channel: SecureChannel
    private let transport: any FrameTransport
    private let clock: any SessionClock
    private var lastHeard: Duration
    private var seq: UInt32 = 0
    private var isUsedUp = false
    /// Never holds a key: the client sends none.
    private var buffer: [UInt8] = []

    init(channel: SecureChannel, transport: any FrameTransport, clock: any SessionClock) {
        self.channel = channel
        self.transport = transport
        self.clock = clock
        lastHeard = clock.continuous
    }

    /// True after 3 s without a valid packet, or when nothing can be sealed any more.
    var isOver: Bool { isUsedUp || clock.continuous - lastHeard > Self.maxSilence }

    var bufferedBytes: Int { transport.bufferedBytes }

    /// The message's `seq`, which an answer names. Nil when the message breaks a limit of the codec, or can't be sealed.
    @discardableResult
    func send(_ body: MessageBody) -> UInt32? {
        let own = seq
        do {
            try Codec.encode(Message(seq: own, body: body), into: &buffer)
        } catch {
            return nil
        }
        seq &+= 1
        do {
            transport.send(try channel.seal(buffer))
            return own
        } catch {
            isUsedUp = true
            return nil
        }
    }

    /// What a new, unaltered packet says, after answering it if it is a `Ping`. Nil for anything else, and for a message
    /// that can't be read, which still shows that the PC is there.
    func receive(_ datagram: [UInt8]) -> MessageBody? {
        // A packet that comes after the limit never revives the session.
        guard !isOver, let bytes = channel.open(datagram) else { return nil }
        hasHeard = true
        lastHeard = clock.continuous
        guard case .success(let message) = Codec.decode(bytes) else { return nil }
        if case .ping(let ping) = message.body {
            let now = clock.touchUs
            send(.pong(Pong(pingUs: ping.sentUs, receivedUs: now, sentUs: now)))
        }
        return message.body
    }

    /// Drops the session's keys.
    func close() {
        channel.close()
    }
}
