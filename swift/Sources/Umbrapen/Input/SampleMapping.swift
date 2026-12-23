// UIKit's values to the protocol's units (spec-v0 §2).

extension PencilTouch {
    /// Nil for a predicted touch, and for a touch or a hover on a surface without a size. An end gets through without one:
    /// a lost end would hold the pen down on the PC, and the frame builder puts it where the pen last was.
    func sample(on surface: SurfaceSize, nowUs: UInt64) -> PenSample? {
        guard !traits.contains(.predicted) else { return nil }
        let isTouching = phase == .down || phase == .move
        guard surface.isUsable || !(isTouching || phase == .hover) else { return nil }
        return PenSample(
            timeUs: touchTimeUs(timestamp, nowUs: nowUs),
            x: limited(x / Double(surface.widthPt), to: 1),
            y: limited(y / Double(surface.heightPt), to: 1),
            pressure01: isTouching && maximumForce > 0 ? limited(force / maximumForce, to: 1) : 0,
            altitudeRad: altitudeRad.isFinite ? limited(altitudeRad, to: MessageDecoder.maxAltitudeRad) : .nan,
            azimuthRad: azimuthRad.isFinite ? limited(turned(azimuthRad), to: MessageDecoder.maxAzimuthRad) : .nan,
            hoverZ01: phase == .hover && hoverZ01 > 0 ? limited(hoverZ01, to: 1) : .nan,
            phase: phase,
            // Later values for an estimated one aren't sent, so there is no `updateIndex`.
            traits: traits.subtracting(.eraser))
    }

    /// Whether UIKit counts from 0 or from -π isn't said, so both become 0 to 2π.
    private func turned(_ angle: Double) -> Double {
        let rest = angle.truncatingRemainder(dividingBy: 2 * .pi)
        return rest < 0 ? rest + 2 * .pi : rest
    }

    /// Between 0 and `max`. What isn't a number is 0.
    private func limited(_ value: Double, to max: Float) -> Float {
        value > 0 ? Swift.min(Float(value), max) : 0
    }
}

/// UIKit's seconds in the µs of the pen's samples. A time that can't be one counts as now.
func touchTimeUs(_ timestamp: Double, nowUs: UInt64) -> UInt64 {
    let us = (timestamp * 1_000_000).rounded()
    // 2^63, far beyond any clock.
    guard us < 0x1p63 else { return nowUs }
    return us > 0 ? UInt64(us) : 0
}

/// From one time to another, below 0 when the second is the earlier one. The plain difference of two unsigned times would
/// crash then.
func microseconds(from start: UInt64, to end: UInt64) -> Int64 {
    Int64(clamping: end) - Int64(clamping: start)
}
