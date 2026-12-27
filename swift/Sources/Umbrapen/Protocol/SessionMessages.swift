// The messages that open, keep and end a session (spec-v0 §3).

/// The client's versions, capabilities and surface size in points.
public struct Hello: Sendable, Equatable {
    public var minVersion: UInt8
    public var maxVersion: UInt8
    public var clientKind: ClientKind
    public var capabilities: Capabilities
    public var surfaceWidthPt: Float
    public var surfaceHeightPt: Float

    public init(
        minVersion: UInt8, maxVersion: UInt8, clientKind: ClientKind, capabilities: Capabilities,
        surfaceWidthPt: Float, surfaceHeightPt: Float
    ) {
        self.minVersion = minVersion
        self.maxVersion = maxVersion
        self.clientKind = clientKind
        self.capabilities = capabilities
        self.surfaceWidthPt = surfaceWidthPt
        self.surfaceHeightPt = surfaceHeightPt
    }
}

public enum ClientKind: UInt8, Sendable {
    case web = 1
    case native = 2
}

/// The `caps` of a `Hello`. Unknown bits are kept.
public struct Capabilities: OptionSet, Sendable {
    public let rawValue: UInt16

    public init(rawValue: UInt16) {
        self.rawValue = rawValue
    }

    public static let hover = Self(rawValue: 1 << 0)
    public static let angles = Self(rawValue: 1 << 1)
    public static let coalesced = Self(rawValue: 1 << 2)
    public static let predicted = Self(rawValue: 1 << 3)
    public static let estimates = Self(rawValue: 1 << 4)
    public static let squeeze = Self(rawValue: 1 << 5)
    public static let doubleTap = Self(rawValue: 1 << 6)
    /// The app changes the pressure itself, so the PC puts no curve on top (ADR 0017). Only for an app that does: a touch
    /// with a pressure of 0 then hovers, and any above 0 draws.
    public static let ownPenFeel = Self(rawValue: 1 << 7)
    /// The app shows pictures in tiles (ADR 0023). Only for an app that does what `PictureEvent.tiles` says: the PC then sends
    /// just what changed. Only a development build of the PC program does it yet.
    public static let takesTiles = Self(rawValue: 1 << 8)
}

public struct HelloAck: Sendable, Equatable {
    public var version: UInt8
    public var maxRateHz: UInt16
    public var contactTimeoutMs: UInt16
    public var rangeTimeoutMs: UInt16
    /// Only for an app with `Capabilities.ownPenFeel`. Nil when none was told, or one that isn't valid.
    public var curve: PCCurve?

    public init(
        version: UInt8, maxRateHz: UInt16, contactTimeoutMs: UInt16, rangeTimeoutMs: UInt16, curve: PCCurve? = nil
    ) {
        self.version = version
        self.maxRateHz = maxRateHz
        self.contactTimeoutMs = contactTimeoutMs
        self.rangeTimeoutMs = rangeTimeoutMs
        self.curve = curve
    }
}

/// The address that the PC listens on (spec-v0 §5, "The PC's address"). Any 4 bytes: nobody has looked yet whether a PC in
/// a home network can have them. Printing or dumping it never shows them, so it is safe in a log by mistake.
public struct OwnAddress: Sendable, Equatable {
    /// 4 bytes, the first number first.
    public var ipv4: [UInt8]

    public init(ipv4: [UInt8]) {
        self.ipv4 = ipv4
    }
}

// All three, as in `SecretKey`.
extension OwnAddress: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {
    public var description: String { "OwnAddress(hidden)" }
    public var debugDescription: String { description }
    public var customMirror: Mirror { Mirror(self, children: []) }
}

/// The new device key.
public struct PairingKey: Sendable, Equatable {
    /// 16 bytes.
    public var keyId: [UInt8]
    public var key: SecretKey

    public init(keyId: [UInt8], key: SecretKey) {
        self.keyId = keyId
        self.key = key
    }
}

/// Sent once the client has stored the key.
public struct PairingKeyAck: Sendable, Equatable {
    /// 16 bytes.
    public var keyId: [UInt8]

    public init(keyId: [UInt8]) {
        self.keyId = keyId
    }
}

/// The device's own name, 1 to 64 bytes of UTF-8.
public struct DeviceName: Sendable, Equatable {
    public var name: String

    public init(name: String) {
        self.name = name
    }
}

public struct Ping: Sendable, Equatable {
    public var sentUs: UInt64

    public init(sentUs: UInt64) {
        self.sentUs = sentUs
    }
}

public struct Pong: Sendable, Equatable {
    /// The `sentUs` of the ping it answers, on the other side's clock.
    public var pingUs: UInt64
    public var receivedUs: UInt64
    public var sentUs: UInt64

    public init(pingUs: UInt64, receivedUs: UInt64, sentUs: UInt64) {
        self.pingUs = pingUs
        self.receivedUs = receivedUs
        self.sentUs = sentUs
    }
}

/// The end of the session.
public struct Bye: Sendable, Equatable {
    public var reason: ByeReason

    public init(reason: ByeReason) {
        self.reason = reason
    }
}

/// Why a session ends. An unknown reason is kept; it means the same as `finished`.
public struct ByeReason: RawRepresentable, Sendable, Equatable {
    public let rawValue: UInt8

    public init(rawValue: UInt8) {
        self.rawValue = rawValue
    }

    public static let finished = Self(rawValue: 1)
    public static let busy = Self(rawValue: 2)
    public static let pairingDenied = Self(rawValue: 3)
    public static let paused = Self(rawValue: 4)
    public static let deviceRemoved = Self(rawValue: 5)
    public static let backSoon = Self(rawValue: 6)
}

/// The keys of one mirroring, one per direction (spec-v0 §5, "Mirroring"). They must differ.
public struct MirrorOffer: Sendable, Equatable {
    public var mirroring: UInt32
    public var agentKey: SecretKey
    public var clientKey: SecretKey

    public init(mirroring: UInt32, agentKey: SecretKey, clientKey: SecretKey) {
        self.mirroring = mirroring
        self.agentKey = agentKey
        self.clientKey = clientKey
    }
}

/// How many of the agent's packets on the picture connection the client has dealt with.
public struct PictureShown: Sendable, Equatable {
    public var shown: UInt64

    public init(shown: UInt64) {
        self.shown = shown
    }
}

/// In the pen session: a touch on the iPad while a mirroring runs or is paused, or its end by the iPad (ADR 0016). It
/// starts nothing.
public struct MirrorSignal: Sendable, Equatable {
    public var timeUs: UInt64
    public var kind: MirrorSignalKind

    public init(timeUs: UInt64, kind: MirrorSignalKind) {
        self.timeUs = timeUs
        self.kind = kind
    }
}

public enum MirrorSignalKind: UInt8, Sendable {
    case touch = 1
    case stop = 2
}

/// In the pen session: when the iPad's display changes, so that the PC can send pictures in time for it (ADR 0023, step 7). It does
/// nothing with it yet.
public struct ScreenFrames: Sendable, Equatable {
    /// One such moment, on the session's clock.
    public var frameUs: UInt64
    /// From one to the next.
    public var everyUs: UInt32

    public init(frameUs: UInt64, everyUs: UInt32) {
        self.frameUs = frameUs
        self.everyUs = everyUs
    }

    /// Another rhythm is refused.
    var isAllowed: Bool { (4_000...50_000).contains(everyUs) }
}
