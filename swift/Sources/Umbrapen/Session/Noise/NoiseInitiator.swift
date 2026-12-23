/// The client's side of `Noise_NNpsk0_25519_ChaChaPoly_SHA256`. The other side is only in the tests.
struct NoiseInitiator {
    /// What a finished handshake gives. Both keys start at counter 0.
    struct Outcome {
        var payload: [UInt8]
        var sendKey: ProtectedKey
        var receiveKey: ProtectedKey
        /// The same on both sides, and different for every handshake. Not secret.
        var handshakeHash: [UInt8]
    }

    /// The first message.
    let message: [UInt8]
    private let state: SymmetricState
    private let ephemeral: EphemeralKey

    /// Nil only if the crypto library fails.
    init?(prologue: [UInt8], psk: ProtectedKey, ephemeral: EphemeralKey, payload: [UInt8]) {
        var state = SymmetricState(prologue: prologue, psk: psk)
        state.mixEphemeral(ephemeral.publicKey)
        guard let ciphertext = state.encryptAndHash(payload) else { return nil }
        message = ephemeral.publicKey + ciphertext
        self.state = state
        self.ephemeral = ephemeral
    }

    /// Nil when this isn't the true reply. It works on a copy of the state, so a forged reply changes nothing. **The same
    /// reply gives the same keys every time:** the caller uses them once.
    func finish(_ reply: [UInt8]) -> Outcome? {
        guard reply.count >= EphemeralKey.publicKeyBytes + ProtectedKey.tagBytes else { return nil }
        let theirs = Array(reply.prefix(EphemeralKey.publicKeyBytes))
        var attempt = state
        attempt.mixEphemeral(theirs)
        guard let secret = ephemeral.sharedSecret(with: theirs) else { return nil }
        attempt.mixSharedSecret(secret)
        guard let payload = attempt.decryptAndHash(Array(reply.dropFirst(EphemeralKey.publicKeyBytes))) else {
            return nil
        }
        let keys = attempt.split()
        return Outcome(
            payload: payload, sendKey: keys.fromInitiator, receiveKey: keys.fromResponder, handshakeHash: attempt.hash)
    }
}
