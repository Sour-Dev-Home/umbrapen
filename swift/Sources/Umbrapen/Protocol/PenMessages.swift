// The messages about the pen and the buttons (spec-v0 §2 and §3).

/// What the pen did at one moment, in the neutral units of spec-v0 §2. NaN means unknown, and equals NaN here.
public struct PenSample: Sendable, Equatable {
    /// The sender's monotonic clock, in microseconds.
    public var timeUs: UInt64
    /// 0..1 of the capture surface, from the left.
    public var x: Float
    /// 0..1 of the capture surface, from the top.
    public var y: Float
    /// 0..1; 0 when not in contact.
    public var pressure01: Float
    /// 0 (flat) to π/2 (upright), or NaN.
    public var altitudeRad: Float
    /// 0 to 2π, clockwise from +x, or NaN.
    public var azimuthRad: Float
    /// 0..1, 1 = farthest; NaN in contact or when unsupported.
    public var hoverZ01: Float
    public var phase: PenPhase
    public var traits: SampleTraits
    /// Matches a later `EstimateUpdate`; 0 = none.
    public var updateIndex: UInt32

    public init(
        timeUs: UInt64, x: Float, y: Float, pressure01: Float, altitudeRad: Float = .nan, azimuthRad: Float = .nan,
        hoverZ01: Float = .nan, phase: PenPhase, traits: SampleTraits = [], updateIndex: UInt32 = 0
    ) {
        self.timeUs = timeUs
        self.x = x
        self.y = y
        self.pressure01 = pressure01
        self.altitudeRad = altitudeRad
        self.azimuthRad = azimuthRad
        self.hoverZ01 = hoverZ01
        self.phase = phase
        self.traits = traits
        self.updateIndex = updateIndex
    }

    public static func == (a: Self, b: Self) -> Bool {
        a.timeUs == b.timeUs && a.phase == b.phase && a.traits == b.traits && a.updateIndex == b.updateIndex
            && isSame(a.x, b.x) && isSame(a.y, b.y) && isSame(a.pressure01, b.pressure01)
            && isSame(a.altitudeRad, b.altitudeRad) && isSame(a.azimuthRad, b.azimuthRad)
            && isSame(a.hoverZ01, b.hoverZ01)
    }
}

public enum PenPhase: UInt8, Sendable {
    case hover = 0
    case down = 1
    case move = 2
    case up = 3
    case cancel = 4
    case leave = 5
}

/// The `flags` of a sample: how it was obtained, and the pen's buttons. Unknown bits are kept.
public struct SampleTraits: OptionSet, Sendable {
    public let rawValue: UInt8

    public init(rawValue: UInt8) {
        self.rawValue = rawValue
    }

    /// A receiver ignores this one: a sample's place in its frame decides whether it is predicted.
    public static let predicted = Self(rawValue: 1 << 0)
    public static let coalesced = Self(rawValue: 1 << 1)
    public static let pressureEstimated = Self(rawValue: 1 << 2)
    public static let anglesEstimated = Self(rawValue: 1 << 3)
    public static let eraser = Self(rawValue: 1 << 4)
    public static let barrel = Self(rawValue: 1 << 5)
}

/// 1 to 32 samples in all, at least one of them real.
public struct PenFrame: Sendable, Equatable {
    /// Goes up by one on each `down`, and wraps.
    public var stroke: UInt16
    public var sentUs: UInt64
    /// Oldest first.
    public var real: [PenSample]
    public var predicted: [PenSample]
    /// The number of the view the pen was drawn on; 0 = none. The agent drops a frame that names another than its own.
    public var view: UInt8

    public init(stroke: UInt16, sentUs: UInt64, real: [PenSample], predicted: [PenSample] = [], view: UInt8 = 0) {
        self.stroke = stroke
        self.sentUs = sentUs
        self.real = real
        self.predicted = predicted
        self.view = view
    }
}

/// Better values for an earlier sample. NaN means unchanged, and equals NaN here.
public struct EstimateUpdate: Sendable, Equatable {
    /// The `updateIndex` of that sample, never 0.
    public var updateIndex: UInt32
    public var pressure01: Float
    public var altitudeRad: Float
    public var azimuthRad: Float

    public init(updateIndex: UInt32, pressure01: Float = .nan, altitudeRad: Float = .nan, azimuthRad: Float = .nan) {
        self.updateIndex = updateIndex
        self.pressure01 = pressure01
        self.altitudeRad = altitudeRad
        self.azimuthRad = azimuthRad
    }

    public static func == (a: Self, b: Self) -> Bool {
        a.updateIndex == b.updateIndex && isSame(a.pressure01, b.pressure01) && isSame(a.altitudeRad, b.altitudeRad)
            && isSame(a.azimuthRad, b.azimuthRad)
    }
}

/// A gesture, never a key or a command: the agent decides what it does (ADR 0013).
public struct ButtonEvent: Sendable, Equatable {
    /// In a finger tap, when the last finger lifted.
    public var timeUs: UInt64
    public var kind: ButtonKind
    /// Only a squeeze has a `began`.
    public var phase: ButtonPhase

    public init(timeUs: UInt64, kind: ButtonKind, phase: ButtonPhase) {
        self.timeUs = timeUs
        self.kind = kind
        self.phase = phase
    }
}

public enum ButtonKind: UInt8, Sendable {
    case doubleTap = 1
    case squeeze = 2
    case twoFingerTap = 3
    case threeFingerTap = 4
}

public enum ButtonPhase: UInt8, Sendable {
    case began = 1
    case ended = 2
}

/// A press of a button on the iPad's bar: a tool, never a key (ADR 0014).
public struct ToolEvent: Sendable, Equatable {
    /// When the button was lifted.
    public var timeUs: UInt64
    public var tool: ToolId
    /// Undo and redo are never held, so only `ended` is valid.
    public var phase: ButtonPhase

    public init(timeUs: UInt64, tool: ToolId, phase: ButtonPhase) {
        self.timeUs = timeUs
        self.tool = tool
        self.phase = phase
    }
}

public enum ToolId: UInt8, Sendable {
    case undo = 1
    case redo = 2
}

/// Without this, a sample with an unknown angle would differ from itself.
private func isSame(_ a: Float, _ b: Float) -> Bool {
    a == b || (a.isNaN && b.isNaN)
}
