/// Turns bytes into messages and back (spec-v0 §3).
public enum Codec {
    /// The most samples in one pen frame, so that a sealed frame fits in one datagram.
    public static let maxSamples = 32

    /// Replaces what `buffer` holds with one message, keeping its memory for the next. It checks sizes, counts and time
    /// offsets, but not field values: the receiver rejects those. After an error the buffer is empty.
    public static func encode(_ message: Message, into buffer: inout [UInt8]) throws(EncodeError) {
        buffer.removeAll(keepingCapacity: true)
        try MessageEncoder.append(message, to: &buffer)
    }

    /// Reads exactly one message. Any bytes are safe: on failure the error says why.
    public static func decode(_ bytes: some Collection<UInt8>) -> Result<Message, DecodeError> {
        do throws(DecodeError) {
            return .success(try MessageDecoder.decode(Array(bytes)))
        } catch {
            return .failure(error)
        }
    }
}
