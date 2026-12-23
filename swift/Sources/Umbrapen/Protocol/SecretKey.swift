/// A key of 32 bytes. Printing or dumping it, or a message that holds it, never shows the bytes, so it is safe in a log
/// by mistake.
public struct SecretKey: Sendable, Equatable {
    public var bytes: [UInt8]

    public init(bytes: [UInt8]) {
        self.bytes = bytes
    }
}

// All three: `print` takes the first, a key inside a message is printed with the second, and `dump` reads the mirror.
extension SecretKey: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {
    public var description: String { "SecretKey(hidden)" }
    public var debugDescription: String { description }
    public var customMirror: Mirror { Mirror(self, children: []) }
}
