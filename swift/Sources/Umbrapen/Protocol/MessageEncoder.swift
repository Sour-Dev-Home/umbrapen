/// Writes messages (spec-v0 §3). Unlike in decoding, a message that breaks a size limit here is a mistake in our own code.
enum MessageEncoder {
    /// Appends the message, or nothing when it breaks a limit. Everything is checked before the first byte is written, so
    /// that no part of a refused message, such as a key, stays behind in the buffer's memory.
    static func append(_ message: Message, to buffer: inout [UInt8]) throws(EncodeError) {
        try check(message.body)
        let start = buffer.count
        buffer.append(WireFormat.version)
        buffer.append(type(of: message.body).rawValue)
        buffer.append(UInt16(0))
        buffer.append(message.seq)
        appendBody(message.body, to: &buffer)

        // The checks keep every message far under the 65,535 bytes that `length` can say.
        let length = UInt16(truncatingIfNeeded: buffer.count - start)
        buffer[start + 2] = UInt8(truncatingIfNeeded: length)
        buffer[start + 3] = UInt8(truncatingIfNeeded: length >> 8)
    }

    private static func type(of body: MessageBody) -> WireFormat.MessageType {
        switch body {
        case .hello: .hello
        case .helloAck: .helloAck
        case .pairingKey: .pairingKey
        case .pairingKeyAck: .pairingKeyAck
        case .deviceName: .deviceName
        case .penFrame: .penFrame
        case .estimateUpdate: .estimateUpdate
        case .buttonEvent: .buttonEvent
        case .diagnostics: .diagnostics
        case .toolEvent: .toolEvent
        case .wantedView: .wantedView
        case .shownView: .shownView
        case .ownAddress: .ownAddress
        case .ping: .ping
        case .pong: .pong
        case .bye: .bye
        case .mirrorOffer: .mirrorOffer
        case .pictureShown: .pictureShown
        case .mirrorSignal: .mirrorSignal
        case .screenFrames: .screenFrames
        }
    }

    /// The parts whose size can vary, and the sample times. The functions below rely on it.
    private static func check(_ body: MessageBody) throws(EncodeError) {
        switch body {
        case .pairingKey(let m):
            try require(m.keyId.count == WireFormat.keyIdBytes, or: .wrongKeySize)
            try require(m.key.bytes.count == WireFormat.keyBytes, or: .wrongKeySize)
        case .pairingKeyAck(let m):
            try require(m.keyId.count == WireFormat.keyIdBytes, or: .wrongKeySize)
        case .mirrorOffer(let m):
            try require(m.agentKey.bytes.count == WireFormat.keyBytes, or: .wrongKeySize)
            try require(m.clientKey.bytes.count == WireFormat.keyBytes, or: .wrongKeySize)
        case .ownAddress(let m):
            try require(m.ipv4.count == WireFormat.ipv4Bytes, or: .wrongAddressSize)
        case .deviceName(let m):
            let count = m.name.utf8.count
            try require(count > 0 && count <= WireFormat.maxNameBytes, or: .wrongNameSize)
        case .diagnostics(let m):
            for stage in [m.event, m.build, m.encrypt, m.wait] {
                try require(stage.counts.count == StageCounts.bucketCount, or: .wrongBucketCount)
            }
        case .penFrame(let m):
            try require(
                !m.real.isEmpty && m.real.count + m.predicted.count <= Codec.maxSamples, or: .wrongSampleCount)
            for sample in m.real {
                try require(isNear(sample.timeUs, m.sentUs), or: .sampleTooFarInTime)
            }
            for sample in m.predicted {
                try require(isNear(sample.timeUs, m.sentUs), or: .sampleTooFarInTime)
            }
        case .helloAck(let m):
            try require(m.curve.map { $0.points.count <= PCCurve.maxPoints } ?? true, or: .wrongPointCount)
        case .hello, .estimateUpdate, .buttonEvent, .toolEvent, .wantedView, .shownView, .ping, .pong, .bye,
            .pictureShown, .mirrorSignal, .screenFrames:
            break
        }
    }

    private static func require(_ valid: Bool, or error: EncodeError) throws(EncodeError) {
        guard valid else { throw error }
    }

    /// Whether the distance between the two fits in an i32.
    private static func isNear(_ timeUs: UInt64, _ sentUs: UInt64) -> Bool {
        timeUs >= sentUs
            ? timeUs - sentUs <= UInt64(Int32.max) : sentUs - timeUs <= UInt64(Int32.min.magnitude)
    }

    private static func appendBody(_ body: MessageBody, to buffer: inout [UInt8]) {
        switch body {
        case .hello(let m):
            buffer.append(m.minVersion)
            buffer.append(m.maxVersion)
            buffer.append(m.clientKind.rawValue)
            buffer.append(m.capabilities.rawValue)
            buffer.append(m.surfaceWidthPt)
            buffer.append(m.surfaceHeightPt)
        case .helloAck(let m):
            buffer.append(m.version)
            buffer.append(m.maxRateHz)
            buffer.append(m.contactTimeoutMs)
            buffer.append(m.rangeTimeoutMs)
            if let curve = m.curve {
                buffer.append(curve.start)
                buffer.append(curve.end)
                buffer.append(curve.power)
                buffer.append(UInt8(curve.points.count))
                for point in curve.points {
                    buffer.append(point.along)
                    buffer.append(point.up)
                }
            }
        case .pairingKey(let m):
            buffer.append(contentsOf: m.keyId)
            buffer.append(contentsOf: m.key.bytes)
        case .pairingKeyAck(let m):
            buffer.append(contentsOf: m.keyId)
        case .deviceName(let m):
            buffer.append(UInt8(truncatingIfNeeded: m.name.utf8.count))
            buffer.append(contentsOf: m.name.utf8)
        case .penFrame(let m):
            appendFrame(m, to: &buffer)
        case .estimateUpdate(let m):
            buffer.append(m.updateIndex)
            buffer.append(m.pressure01)
            buffer.append(m.altitudeRad)
            buffer.append(m.azimuthRad)
        case .buttonEvent(let m):
            buffer.append(m.timeUs)
            buffer.append(m.kind.rawValue)
            buffer.append(m.phase.rawValue)
        case .diagnostics(let m):
            appendDiagnostics(m, to: &buffer)
        case .toolEvent(let m):
            buffer.append(m.timeUs)
            buffer.append(m.tool.rawValue)
            buffer.append(m.phase.rawValue)
        case .wantedView(let m):
            buffer.append(m.timeUs)
            buffer.append(m.left)
            buffer.append(m.top)
            buffer.append(m.size)
        case .shownView(let m):
            buffer.append(m.number)
            buffer.append(m.answers)
            buffer.append(m.monitorWidth)
            buffer.append(m.monitorHeight)
            appendEdges(m.area, to: &buffer)
            appendEdges(m.view, to: &buffer)
            buffer.append(m.fingers)
        case .ownAddress(let m):
            buffer.append(contentsOf: m.ipv4)
        case .ping(let m):
            buffer.append(m.sentUs)
        case .pong(let m):
            buffer.append(m.pingUs)
            buffer.append(m.receivedUs)
            buffer.append(m.sentUs)
        case .bye(let m):
            buffer.append(m.reason.rawValue)
        case .mirrorOffer(let m):
            buffer.append(m.mirroring)
            buffer.append(contentsOf: m.agentKey.bytes)
            buffer.append(contentsOf: m.clientKey.bytes)
        case .pictureShown(let m):
            buffer.append(m.shown)
        case .mirrorSignal(let m):
            buffer.append(m.timeUs)
            buffer.append(m.kind.rawValue)
        case .screenFrames(let m):
            buffer.append(m.frameUs)
            buffer.append(m.everyUs)
        }
    }

    private static func appendEdges(_ edges: PixelEdges, to buffer: inout [UInt8]) {
        buffer.append(edges.left)
        buffer.append(edges.top)
        buffer.append(edges.right)
        buffer.append(edges.bottom)
    }

    private static func appendDiagnostics(_ m: Diagnostics, to buffer: inout [UInt8]) {
        buffer.append(m.waitedFrames)
        buffer.append(m.maxQueuedBytes)
        buffer.append(m.untimedWaits)
        buffer.append(m.belowZero)
        buffer.append(m.lateTimers)
        buffer.append(m.maxLateUs)
        for stage in [m.event, m.build, m.encrypt, m.wait] {
            buffer.append(stage.maxUs)
            for count in stage.counts {
                buffer.append(count)
            }
        }
    }

    private static func appendFrame(_ frame: PenFrame, to buffer: inout [UInt8]) {
        buffer.append(frame.stroke)
        buffer.append(frame.sentUs)
        buffer.append(UInt8(truncatingIfNeeded: frame.real.count))
        buffer.append(UInt8(truncatingIfNeeded: frame.predicted.count))
        for sample in frame.real {
            appendSample(sample, sentUs: frame.sentUs, to: &buffer)
        }
        for sample in frame.predicted {
            appendSample(sample, sentUs: frame.sentUs, to: &buffer)
        }
        if frame.view != 0 {
            buffer.append(frame.view)
        }
    }

    private static func appendSample(_ sample: PenSample, sentUs: UInt64, to buffer: inout [UInt8]) {
        // The wrapped difference is the offset, because the two are near each other.
        buffer.append(Int32(truncatingIfNeeded: sample.timeUs &- sentUs))
        buffer.append(sample.x)
        buffer.append(sample.y)
        buffer.append(sample.pressure01)
        buffer.append(sample.altitudeRad)
        buffer.append(sample.azimuthRad)
        buffer.append(sample.hoverZ01)
        buffer.append(sample.phase.rawValue)
        buffer.append(sample.traits.rawValue)
        buffer.append(sample.updateIndex)
    }
}

extension [UInt8] {
    /// In little-endian order.
    fileprivate mutating func append<T: FixedWidthInteger>(_ value: T) {
        Swift.withUnsafeBytes(of: value.littleEndian) { append(contentsOf: $0) }
    }

    /// Every NaN is written the same way (spec-v0 §3).
    fileprivate mutating func append(_ value: Float) {
        append(value.isNaN ? 0x7FC0_0000 : value.bitPattern)
    }
}
