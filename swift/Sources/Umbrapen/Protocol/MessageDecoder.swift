/// Applies the decoding rules of spec-v0 §3, in their order. The input is untrusted.
enum MessageDecoder {
    // The f32 values nearest to the limits, which are themselves allowed. Not `Float.pi / 2`: Swift rounds `Float.pi`
    // down, so that would refuse an upright pen.
    static let maxAltitudeRad = Float(Double.pi / 2)
    static let maxAzimuthRad = Float(Double.pi * 2)

    static func decode(_ bytes: [UInt8]) throws(DecodeError) -> Message {
        guard bytes.count >= WireFormat.headerBytes else { throw .tooShort }
        var reader = BodyReader(bytes)
        let version: UInt8 = reader.integer()
        let type: UInt8 = reader.integer()
        let length: UInt16 = reader.integer()
        let seq: UInt32 = reader.integer()
        guard version == WireFormat.version else { throw .badVersion }
        guard Int(length) == bytes.count else { throw .lengthMismatch }
        guard let type = WireFormat.MessageType(rawValue: type) else { throw .unknownType }
        return Message(seq: seq, body: try body(type, &reader))
    }

    private static func body(_ type: WireFormat.MessageType, _ r: inout BodyReader) throws(DecodeError) -> MessageBody {
        switch type {
        case .hello: .hello(try hello(&r))
        case .helloAck:
            .helloAck(
                try whole(&r) {
                    HelloAck(
                        version: $0.integer(), maxRateHz: $0.integer(), contactTimeoutMs: $0.integer(),
                        rangeTimeoutMs: $0.integer(), curve: curve(&$0))
                })
        case .pairingKey:
            .pairingKey(try whole(&r) { PairingKey(keyId: Array($0.take(WireFormat.keyIdBytes)), key: key(&$0)) })
        case .pairingKeyAck:
            .pairingKeyAck(try whole(&r) { PairingKeyAck(keyId: Array($0.take(WireFormat.keyIdBytes))) })
        case .deviceName: .deviceName(try deviceName(&r))
        case .penFrame: .penFrame(try penFrame(&r))
        case .estimateUpdate: .estimateUpdate(try estimateUpdate(&r))
        case .buttonEvent: .buttonEvent(try buttonEvent(&r))
        case .diagnostics: .diagnostics(try diagnostics(&r))
        case .toolEvent: .toolEvent(try toolEvent(&r))
        case .wantedView: .wantedView(try wantedView(&r))
        case .shownView: .shownView(try shownView(&r))
        case .ownAddress: .ownAddress(try whole(&r) { OwnAddress(ipv4: Array($0.take(WireFormat.ipv4Bytes))) })
        case .ping: .ping(try whole(&r) { Ping(sentUs: $0.integer()) })
        case .pong:
            .pong(try whole(&r) { Pong(pingUs: $0.integer(), receivedUs: $0.integer(), sentUs: $0.integer()) })
        case .bye: .bye(try whole(&r) { Bye(reason: ByeReason(rawValue: $0.integer())) })
        case .mirrorOffer: .mirrorOffer(try mirrorOffer(&r))
        case .pictureShown: .pictureShown(try whole(&r) { PictureShown(shown: $0.integer()) })
        case .mirrorSignal: .mirrorSignal(try mirrorSignal(&r))
        case .screenFrames: .screenFrames(try screenFrames(&r))
        }
    }

    private static func screenFrames(_ r: inout BodyReader) throws(DecodeError) -> ScreenFrames {
        let frames = try whole(&r) { ScreenFrames(frameUs: $0.integer(), everyUs: $0.integer()) }
        try require(frames.isAllowed)
        return frames
    }

    private static func mirrorSignal(_ r: inout BodyReader) throws(DecodeError) -> MirrorSignal {
        let (timeUs, kind) = try whole(&r) { ($0.integer(UInt64.self), $0.integer(UInt8.self)) }
        return MirrorSignal(timeUs: timeUs, kind: try known(kind))
    }

    /// What `read` returns, unless the body ended before it was done. Field values are looked at only after this.
    private static func whole<T>(_ r: inout BodyReader, _ read: (inout BodyReader) -> T) throws(DecodeError) -> T {
        let value = read(&r)
        guard !r.isTruncated else { throw .truncated }
        return value
    }

    private static func key(_ r: inout BodyReader) -> SecretKey {
        SecretKey(bytes: Array(r.take(WireFormat.keyBytes)))
    }

    private static func hello(_ r: inout BodyReader) throws(DecodeError) -> Hello {
        let (minVersion, maxVersion, kind, capabilities, width, height) = try whole(&r) {
            (
                $0.integer(UInt8.self), $0.integer(UInt8.self), $0.integer(UInt8.self), $0.integer(UInt16.self),
                $0.float(), $0.float()
            )
        }
        try require(minVersion <= maxVersion)
        let clientKind: ClientKind = try known(kind)
        try requireSize(width)
        try requireSize(height)
        return Hello(
            minVersion: minVersion, maxVersion: maxVersion, clientKind: clientKind,
            capabilities: Capabilities(rawValue: capabilities), surfaceWidthPt: width, surfaceHeightPt: height)
    }

    /// The appended curve, or nil: a curve that is cut short or out of range is none, never an error.
    private static func curve(_ r: inout BodyReader) -> PCCurve? {
        guard r.remaining >= WireFormat.curveFixedBytes else { return nil }
        var curve = PCCurve(start: r.float(), end: r.float(), power: r.float())
        // Before the points, so that a claimed count never decides how much memory is reserved.
        let count = Int(r.integer(UInt8.self))
        guard count <= PCCurve.maxPoints, r.remaining >= count * WireFormat.curvePointBytes else { return nil }
        for _ in 0..<count { curve.points.append(PCCurve.Point(along: r.float(), up: r.float())) }
        return curve.isValid ? curve : nil
    }

    private static func deviceName(_ r: inout BodyReader) throws(DecodeError) -> DeviceName {
        let bytes = try whole(&r) { $0.take(Int($0.integer(UInt8.self))) }
        try require(!bytes.isEmpty && bytes.count <= WireFormat.maxNameBytes)
        // This never fails: it puts U+FFFD where the bytes aren't UTF-8, and then they no longer match.
        let name = String(decoding: bytes, as: UTF8.self)
        guard name.utf8.elementsEqual(bytes) else { throw .invalidText }
        return DeviceName(name: name)
    }

    private static func estimateUpdate(_ r: inout BodyReader) throws(DecodeError) -> EstimateUpdate {
        let update = try whole(&r) {
            EstimateUpdate(
                updateIndex: $0.integer(), pressure01: $0.float(), altitudeRad: $0.float(), azimuthRad: $0.float())
        }
        try require(update.updateIndex != 0)
        try requireInRangeOrNaN(update.pressure01, upTo: 1)
        try requireInRangeOrNaN(update.altitudeRad, upTo: maxAltitudeRad)
        try requireInRangeOrNaN(update.azimuthRad, upTo: maxAzimuthRad)
        return update
    }

    private static func buttonEvent(_ r: inout BodyReader) throws(DecodeError) -> ButtonEvent {
        let (timeUs, kind, phase) = try whole(&r) {
            ($0.integer(UInt64.self), $0.integer(UInt8.self), $0.integer(UInt8.self))
        }
        let event = ButtonEvent(timeUs: timeUs, kind: try known(kind), phase: try known(phase))
        try require(event.phase == .ended || event.kind == .squeeze)
        return event
    }

    private static func toolEvent(_ r: inout BodyReader) throws(DecodeError) -> ToolEvent {
        let (timeUs, tool, phase) = try whole(&r) {
            ($0.integer(UInt64.self), $0.integer(UInt8.self), $0.integer(UInt8.self))
        }
        let event = ToolEvent(timeUs: timeUs, tool: try known(tool), phase: try known(phase))
        // Undo and redo are pressed once: neither is held, so they have no beginning.
        try require(event.phase == .ended)
        return event
    }

    private static func wantedView(_ r: inout BodyReader) throws(DecodeError) -> WantedView {
        let wanted = try whole(&r) {
            WantedView(timeUs: $0.integer(), left: $0.float(), top: $0.float(), size: $0.float())
        }
        for value in [wanted.left, wanted.top, wanted.size] {
            guard !value.isNaN else { throw .notANumber }
            try require(value.isFinite)
        }
        return wanted
    }

    private static func shownView(_ r: inout BodyReader) throws(DecodeError) -> ShownView {
        let shown = try whole(&r) {
            ShownView(
                number: $0.integer(), answers: $0.integer(), monitorWidth: $0.integer(), monitorHeight: $0.integer(),
                area: edges(&$0), view: edges(&$0), fingers: $0.integer())
        }
        let monitor = PixelEdges(left: 0, top: 0, right: shown.monitorWidth, bottom: shown.monitorHeight)
        try require(shown.number != 0 && shown.area.isWithin(monitor) && shown.view.isWithin(shown.area))
        return shown
    }

    private static func edges(_ r: inout BodyReader) -> PixelEdges {
        PixelEdges(left: r.integer(), top: r.integer(), right: r.integer(), bottom: r.integer())
    }

    private static func mirrorOffer(_ r: inout BodyReader) throws(DecodeError) -> MirrorOffer {
        let offer = try whole(&r) {
            MirrorOffer(mirroring: $0.integer(), agentKey: key(&$0), clientKey: key(&$0))
        }
        // With one key for both directions, the two sides would use the same nonces.
        try require(offer.agentKey != offer.clientKey)
        return offer
    }

    private static func diagnostics(_ r: inout BodyReader) throws(DecodeError) -> Diagnostics {
        // Before the fields, so that a short message reserves nothing.
        guard r.remaining >= WireFormat.diagnosticsBodyBytes else { throw .truncated }
        let d = Diagnostics(
            waitedFrames: r.integer(), maxQueuedBytes: r.integer(), untimedWaits: r.integer(), belowZero: r.integer(),
            lateTimers: r.integer(), maxLateUs: r.integer(), event: stage(&r), build: stage(&r), encrypt: stage(&r),
            wait: stage(&r))
        for count in [d.waitedFrames, d.untimedWaits, d.belowZero, d.lateTimers] {
            try require(count <= StageCounts.maxCount)
        }
        try require(d.maxQueuedBytes <= Diagnostics.maxQueuedBytesLimit)
        try require(d.maxLateUs <= StageCounts.maxTimeUs)
        for stage in [d.event, d.build, d.encrypt, d.wait] {
            try require(stage.maxUs <= StageCounts.maxTimeUs)
            try require(stage.counts.allSatisfy { $0 <= StageCounts.maxCount })
        }
        return d
    }

    private static func stage(_ r: inout BodyReader) -> StageCounts {
        let maxUs: UInt32 = r.integer()
        var counts: [UInt16] = []
        counts.reserveCapacity(StageCounts.bucketCount)
        for _ in 0..<StageCounts.bucketCount {
            counts.append(r.integer())
        }
        return StageCounts(maxUs: maxUs, counts: counts)
    }

    private static func penFrame(_ r: inout BodyReader) throws(DecodeError) -> PenFrame {
        let (stroke, sentUs, realCount, predictedCount) = try whole(&r) {
            ($0.integer(UInt16.self), $0.integer(UInt64.self), Int($0.integer(UInt8.self)), Int($0.integer(UInt8.self)))
        }
        // Both before the samples, so that a claimed count never decides how much memory is reserved.
        let count = realCount + predictedCount
        try require(realCount > 0 && count <= Codec.maxSamples)
        guard r.remaining >= count * WireFormat.sampleBytes else { throw .truncated }

        let real = try samples(realCount, sentUs: sentUs, &r)
        let predicted = try samples(predictedCount, sentUs: sentUs, &r)
        let view: UInt8 = r.remaining > 0 ? r.integer() : 0
        return PenFrame(stroke: stroke, sentUs: sentUs, real: real, predicted: predicted, view: view)
    }

    private static func samples(
        _ count: Int, sentUs: UInt64, _ r: inout BodyReader
    ) throws(DecodeError) -> [PenSample] {
        var samples: [PenSample] = []
        samples.reserveCapacity(count)
        for _ in 0..<count {
            samples.append(try sample(sentUs: sentUs, &r))
        }
        return samples
    }

    /// The caller has checked that a whole sample is left.
    private static func sample(sentUs: UInt64, _ r: inout BodyReader) throws(DecodeError) -> PenSample {
        let offsetUs: Int32 = r.integer()
        let distanceUs = UInt64(offsetUs.magnitude)
        let (timeUs, isOutside) =
            offsetUs < 0 ? sentUs.subtractingReportingOverflow(distanceUs) : sentUs.addingReportingOverflow(distanceUs)
        try require(!isOutside)
        // The first bad field gives the error, so each is checked as it is read.
        return PenSample(
            timeUs: timeUs, x: try inRange(r.float(), upTo: 1), y: try inRange(r.float(), upTo: 1),
            pressure01: try inRange(r.float(), upTo: 1),
            altitudeRad: try requireInRangeOrNaN(r.float(), upTo: maxAltitudeRad),
            azimuthRad: try requireInRangeOrNaN(r.float(), upTo: maxAzimuthRad),
            hoverZ01: try requireInRangeOrNaN(r.float(), upTo: 1), phase: try known(r.integer()),
            traits: SampleTraits(rawValue: r.integer()), updateIndex: r.integer())
    }

    private static func require(_ valid: Bool) throws(DecodeError) {
        guard valid else { throw .outOfRange }
    }

    private static func known<T: RawRepresentable>(_ value: UInt8) throws(DecodeError) -> T where T.RawValue == UInt8 {
        guard let known = T(rawValue: value) else { throw .outOfRange }
        return known
    }

    private static func inRange(_ value: Float, upTo top: Float) throws(DecodeError) -> Float {
        guard !value.isNaN else { throw .notANumber }
        try require(value >= 0 && value <= top)
        return value
    }

    @discardableResult
    private static func requireInRangeOrNaN(_ value: Float, upTo top: Float) throws(DecodeError) -> Float {
        value.isNaN ? value : try inRange(value, upTo: top)
    }

    private static func requireSize(_ value: Float) throws(DecodeError) {
        guard !value.isNaN else { throw .notANumber }
        try require(value > 0 && value.isFinite)
    }
}
