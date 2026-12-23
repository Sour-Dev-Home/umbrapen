/// One pairing with a PC. `key` opens a session, so it belongs in the Keychain alone.
public struct StoredPairing: Sendable, Equatable {
    public var address: PCAddress
    /// 16 bytes.
    public var keyId: [UInt8]
    public var key: SecretKey
    /// Only for an unproven one: the PC once gave a valid reply to this key, so its silence means nothing any more.
    public var wasAnswered: Bool
    /// Only for an unproven one: how many tries the PC left without any answer.
    public var silentTries: UInt8

    public init(
        address: PCAddress, keyId: [UInt8], key: SecretKey, wasAnswered: Bool = false, silentTries: UInt8 = 0
    ) {
        self.address = address
        self.keyId = keyId
        self.key = key
        self.wasAnswered = wasAnswered
        self.silentTries = silentTries
    }

    /// Nil when what was stored has the wrong size.
    var keys: PairingKeys? {
        guard keyId.count == WireFormat.keyIdBytes, key.bytes.count == WireFormat.keyBytes else { return nil }
        return PairingKeys(keyId: keyId, key: ProtectedKey(key.bytes))
    }
}

/// All that is stored on the iPad: one pairing, and for a while the one that takes its place (spec-v0 §5, "Two stored
/// pairings").
public struct StoredPairings: Sendable, Equatable {
    /// The PC is known to have saved it.
    public var proven: StoredPairing?
    /// The PC gave its key, but may not have saved it.
    public var unproven: StoredPairing?

    public init(proven: StoredPairing? = nil, unproven: StoredPairing? = nil) {
        self.proven = proven
        self.unproven = unproven
    }
}

/// Keeps the pairings (ADR 0019, "The device key"). In the app that is one item of the Keychain. Each call returns when it is
/// done. An error must hold no part of a key.
public protocol PairingStorage {
    /// Empty when there is nothing, and also when what is stored can't be understood. Throws when it can't be read now, such
    /// as while the iPad is locked.
    func load() throws -> StoredPairings
    /// Takes the place of everything stored, in one step: when it throws or the app is killed, either the old or the new is
    /// there as a whole. **Returns only once it is stored for good:** the PC is told so next.
    func save(_ pairings: StoredPairings) throws
    /// Deletes everything. Without anything stored it does nothing.
    func delete() throws
}
