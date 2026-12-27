/// The numbers of the wire format (spec-v0 §3).
enum WireFormat {
    static let version: UInt8 = 0
    static let headerBytes = 8
    static let keyIdBytes = 16
    static let keyBytes = 32
    static let maxNameBytes = 64
    static let ipv4Bytes = 4
    static let sampleBytes = 34
    static let curveFixedBytes = 13
    static let curvePointBytes = 8
    static let diagnosticsBodyBytes = 16 + 4 * (4 + 2 * StageCounts.bucketCount)

    enum MessageType: UInt8 {
        case hello = 0x01
        case helloAck = 0x02
        case pairingKey = 0x03
        case pairingKeyAck = 0x04
        case deviceName = 0x05
        case penFrame = 0x10
        case estimateUpdate = 0x11
        case buttonEvent = 0x12
        case diagnostics = 0x13
        case toolEvent = 0x14
        case wantedView = 0x15
        case shownView = 0x16
        case ownAddress = 0x17
        case ping = 0x20
        case pong = 0x21
        case bye = 0x30
        case mirrorOffer = 0x40
        case pictureShown = 0x41
        case mirrorSignal = 0x42
        case screenFrames = 0x43
    }
}
