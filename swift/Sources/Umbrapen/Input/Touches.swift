/// What a finger or the Pencil did, as UIKit tells it. A touch that rests has moved.
public enum TouchPhase: Sendable {
    case began, moved, ended
    /// The system took the touch away.
    case cancelled
}

public enum TouchKind: Sendable {
    case finger, pencil
}

/// One touch of the Pencil on the drawing surface, or its hover above it, in UIKit's units
/// (docs/raw-sources/apple-uikit-pencil-input.md). Numbers that can't be are put right or count as unknown.
public struct PencilTouch: Sendable, Equatable {
    public var phase: PenPhase
    /// In points, from the surface's top left corner.
    public var x: Double
    public var y: Double
    /// `force`: 1 is an average touch. Apple states no upper bound but `maximumPossibleForce`.
    public var force: Double
    /// `maximumPossibleForce`. Without one, the pressure is 0.
    public var maximumForce: Double
    /// `altitudeAngle`, or NaN.
    public var altitudeRad: Double
    /// `azimuthAngle(in:)` of the surface, or NaN.
    public var azimuthRad: Double
    /// `zOffset`, 1 = farthest. NaN when it isn't known; 0 counts as that too, because it is what a device without it says.
    public var hoverZ01: Double
    /// `timestamp`, in seconds.
    public var timestamp: Double
    /// `coalesced`, and what `estimatedProperties` holds. One that is `predicted` is dropped. The eraser is chosen on the bar.
    public var traits: SampleTraits

    public init(
        phase: PenPhase, x: Double, y: Double, force: Double, maximumForce: Double, altitudeRad: Double = .nan,
        azimuthRad: Double = .nan, hoverZ01: Double = .nan, timestamp: Double, traits: SampleTraits = []
    ) {
        self.phase = phase
        self.x = x
        self.y = y
        self.force = force
        self.maximumForce = maximumForce
        self.altitudeRad = altitudeRad
        self.azimuthRad = azimuthRad
        self.hoverZ01 = hoverZ01
        self.timestamp = timestamp
        self.traits = traits
    }
}

extension [PencilTouch] {
    /// Coalesced touches may each say that they began [NEEDS VERIFICATION]. The PC would get a down, a cancel and another
    /// down, so the later ones count as moves.
    func beganOnce() -> [PencilTouch] {
        guard let first = firstIndex(where: { $0.phase == .down }) else { return self }
        var touches = self
        for i in touches.indices where i > first && touches[i].phase == .down { touches[i].phase = .move }
        return touches
    }
}
