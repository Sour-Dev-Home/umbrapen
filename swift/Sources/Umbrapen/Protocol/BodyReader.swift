/// Reads little-endian fields. Past the end it returns zeros and sets `isTruncated`.
struct BodyReader {
    private var rest: ArraySlice<UInt8>
    private(set) var isTruncated = false

    init(_ bytes: [UInt8]) {
        rest = bytes[...]
    }

    var remaining: Int { rest.count }

    /// The next `count` bytes, or none when fewer are left.
    mutating func take(_ count: Int) -> ArraySlice<UInt8> {
        guard count <= rest.count else {
            isTruncated = true
            rest = []
            return []
        }
        let field = rest.prefix(count)
        rest = rest.dropFirst(count)
        return field
    }

    mutating func integer<T: FixedWidthInteger>(_: T.Type = T.self) -> T {
        // The last byte is the highest. `<<` drops what doesn't fit instead of trapping.
        take(MemoryLayout<T>.size).reversed().reduce(0) { value, byte in value << 8 | T(truncatingIfNeeded: byte) }
    }

    mutating func float() -> Float {
        Float(bitPattern: integer())
    }
}
