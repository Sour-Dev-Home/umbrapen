/// One protocol message (spec-v0 §3). `seq` is the sender's counter, +1 per message in each direction.
public struct Message: Sendable, Equatable {
    public var seq: UInt32
    public var body: MessageBody

    public init(seq: UInt32, body: MessageBody) {
        self.seq = seq
        self.body = body
    }
}

/// What a message says, by its type (spec-v0 §3).
public enum MessageBody: Sendable, Equatable {
    case hello(Hello)
    case helloAck(HelloAck)
    case pairingKey(PairingKey)
    case pairingKeyAck(PairingKeyAck)
    case deviceName(DeviceName)
    case penFrame(PenFrame)
    case estimateUpdate(EstimateUpdate)
    case buttonEvent(ButtonEvent)
    case diagnostics(Diagnostics)
    case toolEvent(ToolEvent)
    case wantedView(WantedView)
    case shownView(ShownView)
    case ownAddress(OwnAddress)
    case ping(Ping)
    case pong(Pong)
    case bye(Bye)
    case mirrorOffer(MirrorOffer)
    case pictureShown(PictureShown)
    case mirrorSignal(MirrorSignal)
    case screenFrames(ScreenFrames)
}
