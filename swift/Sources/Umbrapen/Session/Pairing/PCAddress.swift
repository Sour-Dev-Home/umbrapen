/// Where the PC listens: an IPv4 address and a port. The PC opens its port on nothing else.
public struct PCAddress: Sendable, Equatable {
    static let ipv4Bytes = 4

    /// 4 bytes, the first number first.
    public let ipv4: [UInt8]
    public let port: UInt16

    /// Nil for another size than 4 bytes, for port 0, and for an address that no computer can have: one that starts with
    /// 0, multicast, and what is reserved above it.
    public init?(ipv4: [UInt8], port: UInt16) {
        guard ipv4.count == Self.ipv4Bytes, let first = ipv4.first, (1...223).contains(first), port != 0 else {
            return nil
        }
        self.ipv4 = ipv4
        self.port = port
    }

    /// Such as `192.168.1.20:47810`, with every number written the shortest way.
    init?(_ text: ArraySlice<UInt8>) {
        let parts = text.split(separator: UInt8(ascii: ":"), omittingEmptySubsequences: false)
        guard parts.count == 2, let port = Self.number(parts[1], as: UInt16.self) else { return nil }
        let fields = parts[0].split(separator: UInt8(ascii: "."), omittingEmptySubsequences: false)
        self.init(ipv4: fields.compactMap { Self.number($0, as: UInt8.self) }, port: port)
        guard fields.count == Self.ipv4Bytes else { return nil }
    }

    /// Such as `192.168.1.20`.
    public var host: String {
        ipv4.map(String.init).joined(separator: ".")
    }

    /// Digits only: Swift's own reading also takes a sign and zeros in front.
    private static func number<T: FixedWidthInteger>(_ digits: ArraySlice<UInt8>, as _: T.Type) -> T? {
        guard let number = T(String(decoding: digits, as: UTF8.self)), String(number).utf8.elementsEqual(digits) else {
            return nil
        }
        return number
    }
}
