/// Noise's SymmetricState and the parts of its HandshakeState that both sides share, for
/// `Noise_NNpsk0_25519_ChaChaPoly_SHA256` only (spec-v0 §5, ADR 0011). The names are those of the Noise specification, §5.
/// The twins are agent/src/Session/Noise and web/src/session/noise.ts.
///
/// A copy is independent, so a reply can be tried on one. Encrypt on one copy only: a second would use a counter again.
struct SymmetricState: HiddenContent {
    private static let protocolName = "Noise_NNpsk0_25519_ChaChaPoly_SHA256"

    private(set) var hash: [UInt8]
    private var chainingKey: ProtectedKey
    private var key: ProtectedKey
    private var counter: UInt64 = 0

    /// Starts a handshake: the protocol name, the prologue, then the `psk` token.
    init(prologue: [UInt8], psk: ProtectedKey) {
        // The name is longer than a hash, so Noise starts from its hash.
        let start = sha256(Array(Self.protocolName.utf8))
        let output = ProtectedKey(start).derive(3, from: psk)
        hash = output[1].hash(after: sha256(start + prologue))
        chainingKey = output[0]
        key = output[2]
    }

    /// The `e` token. In a handshake with a pre-shared key it also changes the key (§9.2).
    mutating func mixEphemeral(_ publicKey: [UInt8]) {
        hash = sha256(hash + publicKey)
        setKeys(chainingKey.derive(2, from: publicKey))
    }

    /// The `ee` token.
    mutating func mixSharedSecret(_ secret: ProtectedKey) {
        setKeys(chainingKey.derive(2, from: secret))
    }

    mutating func encryptAndHash(_ plaintext: [UInt8]) -> [UInt8]? {
        let used = counter
        counter += 1
        guard let ciphertext = key.seal(plaintext, counter: used, authenticating: hash) else { return nil }
        hash = sha256(hash + ciphertext)
        return ciphertext
    }

    /// Nil when anything was altered: this state is of no more use then.
    mutating func decryptAndHash(_ ciphertext: [UInt8]) -> [UInt8]? {
        guard let plaintext = key.open(ciphertext, counter: counter, authenticating: hash) else { return nil }
        counter += 1
        hash = sha256(hash + ciphertext)
        return plaintext
    }

    func split() -> (fromInitiator: ProtectedKey, fromResponder: ProtectedKey) {
        let output = chainingKey.derive(2, from: [])
        return (output[0], output[1])
    }

    private mutating func setKeys(_ output: [ProtectedKey]) {
        chainingKey = output[0]
        key = output[1]
        counter = 0
    }
}
