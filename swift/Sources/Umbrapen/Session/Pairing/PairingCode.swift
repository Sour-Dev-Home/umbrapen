/// What a QR code of the PC says: where the PC is, and the secret that pairs with it once (spec-v0 §5, "Pairing", step 1).
/// The text itself holds the secret too: never log, store or show it.
public struct PairingCode: Sendable {
    public let address: PCAddress
    let keys: PairingKeys
}

extension PairingCode {
    private static let version: UInt8 = 1
    /// The version, the key id and the secret: all that a web address holds after its `#`.
    private static let secretBytes = 1 + WireFormat.keyIdBytes + WireFormat.keyBytes
    /// In a release the PC's address and port follow.
    private static let releaseBytes = secretBytes + PCAddress.ipv4Bytes + 2
    private static let releaseStart = Array("UMBRAPEN ".utf8)
    private static let webStart = Array("http://".utf8)
    /// More than either form has. Of anything longer only the start is looked at.
    private static let maxTextBytes = 128

    /// Nil for every text that isn't exactly one of the two forms. Any text is safe.
    public init?(_ text: String) {
        let text = Array(text.utf8.prefix(Self.maxTextBytes + 1))
        guard text.count <= Self.maxTextBytes else { return nil }
        if text.starts(with: Self.releaseStart) {
            self.init(release: text.dropFirst(Self.releaseStart.count))
        } else if text.starts(with: Self.webStart) {
            self.init(web: text.dropFirst(Self.webStart.count))
        } else {
            return nil
        }
    }

    private init?(release text: ArraySlice<UInt8>) {
        guard let content = Base64URL.decode(text, count: Self.releaseBytes) else { return nil }
        var rest = BodyReader(Array(content.dropFirst(Self.secretBytes)))
        let ipv4 = Array(rest.take(PCAddress.ipv4Bytes))
        guard let address = PCAddress(ipv4: ipv4, port: rest.integer()) else { return nil }
        self.init(content.prefix(Self.secretBytes), address: address)
    }

    /// `192.168.1.20:47810/#`, then the secret: the address that a development build shows for the Safari page.
    private init?(web text: ArraySlice<UInt8>) {
        guard let end = text.firstIndex(of: UInt8(ascii: "/")),
            let address = PCAddress(text[..<end]),
            text[end...].starts(with: "/#".utf8),
            let content = Base64URL.decode(text[end...].dropFirst(2), count: Self.secretBytes)
        else { return nil }
        self.init(content[...], address: address)
    }

    /// `content` has `secretBytes` bytes.
    private init?(_ content: ArraySlice<UInt8>, address: PCAddress) {
        var reader = BodyReader(Array(content))
        guard reader.integer(UInt8.self) == Self.version else { return nil }
        self.init(
            address: address,
            keys: PairingKeys(
                keyId: Array(reader.take(WireFormat.keyIdBytes)),
                key: ProtectedKey(Array(reader.take(WireFormat.keyBytes)))))
    }
}
