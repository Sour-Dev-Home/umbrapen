/// Why bytes were rejected. The order of the checks is in spec-v0 §3, "Decoding rules".
public enum DecodeError: Error, Equatable {
    case tooShort
    case badVersion
    case lengthMismatch
    case unknownType
    case truncated
    case notANumber
    case outOfRange
    case invalidText
}

/// Why a message can't be written: a mistake in the calling code.
public enum EncodeError: Error, Equatable {
    /// A key isn't 32 bytes, or a key id isn't 16.
    case wrongKeySize
    /// A device name isn't 1 to 64 bytes of UTF-8.
    case wrongNameSize
    /// An IPv4 address isn't 4 bytes.
    case wrongAddressSize
    /// A frame doesn't have 1 to 32 samples, or has no real one.
    case wrongSampleCount
    /// A sample's time is more than an i32 of microseconds from its frame's.
    case sampleTooFarInTime
    /// A stage doesn't have 24 counts.
    case wrongBucketCount
    /// A curve has more than 6 points.
    case wrongPointCount
}
