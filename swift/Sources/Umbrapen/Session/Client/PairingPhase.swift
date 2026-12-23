/// A session opened with the QR secret (spec-v0 §5, "Pairing", steps 3 to 5). Pen input has no place in it.
struct PairingPhase {
    private static let nameEvery = Duration.milliseconds(250)

    enum Key {
        case none
        /// The PC sent it, but the iPad couldn't store it. Each copy is another chance.
        case notStored
        /// The PC has saved the key only once it says so.
        case stored(PairingKeys)
    }

    let link: SessionLink
    private(set) var key = Key.none
    private let address: PCAddress
    private let deviceName: String
    private var nextName: Duration

    init(link: SessionLink, address: PCAddress, deviceName: String, now: Duration) {
        self.link = link
        self.address = address
        self.deviceName = deviceName
        nextName = now
    }

    /// Sends the name until the PC answers it.
    mutating func tick(_ now: Duration) {
        guard case .none = key, now >= nextName else { return }
        nextName = now + Self.nameEvery
        link.send(.deviceName(DeviceName(name: deviceName)))
    }

    /// Stores the key, and only then answers it and every later copy.
    mutating func receive(_ given: PairingKey, keeper: inout PairingKeeper) {
        if case .stored(let own) = key {
            // The PC gives one key in a session.
            guard own.keyId == given.keyId else { return }
        } else {
            do {
                try keeper.add(StoredPairing(address: address, keyId: given.keyId, key: given.key))
                key = .stored(PairingKeys(keyId: given.keyId, key: ProtectedKey(given.key.bytes)))
            } catch {
                key = .notStored
                return
            }
        }
        link.send(.pairingKeyAck(PairingKeyAck(keyId: given.keyId)))
    }

    /// 1 to 64 bytes of UTF-8, as `DeviceName` needs.
    static func fitting(_ name: String) -> String {
        var fitted = String.UnicodeScalarView()
        var count = 0
        for scalar in name.unicodeScalars {
            count += UTF8.width(scalar)
            guard count <= WireFormat.maxNameBytes else { break }
            fitted.append(scalar)
        }
        return fitted.isEmpty ? "iPad" : String(fitted)
    }
}
