/// What happens to the stored pairings, with a memory for a deletion that failed: those keys must go, and are never handed
/// out meanwhile.
struct PairingKeeper {
    private static let deleteAgainEvery = Duration.seconds(1)

    /// The earlier pairing has the same key id, so one couldn't be told from the other.
    struct KeyIdTaken: Error {}

    private enum Debt {
        case keys(Set<[UInt8]>)
        case everything
    }

    private let storage: any PairingStorage
    private var debt: Debt?
    private var deleteAgainAt = Duration.zero

    init(_ storage: any PairingStorage) {
        self.storage = storage
    }

    var owesDeletion: Bool { debt != nil }

    /// Without what must go.
    func load() throws -> StoredPairings {
        switch debt {
        case nil:
            return try storage.load()
        case .everything:
            return StoredPairings()
        case .keys(let ids):
            let stored = try storage.load()
            return StoredPairings(
                proven: stored.proven.flatMap { ids.contains($0.keyId) ? nil : $0 },
                unproven: stored.unproven.flatMap { ids.contains($0.keyId) ? nil : $0 })
        }
    }

    /// Stores a new pairing beside the earlier one.
    mutating func add(_ new: StoredPairing) throws {
        let stored = try load()
        var earlier = stored.proven ?? stored.unproven
        guard earlier?.keyId != new.keyId else { throw KeyIdTaken() }
        earlier?.wasAnswered = false
        earlier?.silentTries = 0
        try save(StoredPairings(proven: earlier, unproven: new))
    }

    /// Makes this pairing the only one. False when that failed: then both are still there.
    mutating func keepOnly(_ keyId: [UInt8]) -> Bool {
        do {
            let stored = try load()
            guard var kept = [stored.unproven, stored.proven].compactMap({ $0 }).first(where: { $0.keyId == keyId })
            else { return false }
            kept.wasAnswered = false
            kept.silentTries = 0
            try save(StoredPairings(proven: kept))
            return true
        } catch {
            return false
        }
    }

    /// Stores where the PC with this key listens now. The other pairing moves too if it had the same address. When that fails,
    /// the old addresses stay, and the next `HelloAck` is another chance.
    mutating func move(_ keyId: [UInt8], to address: PCAddress) {
        guard var stored = try? load(),
            let old = [stored.unproven, stored.proven].compactMap({ $0 }).first(where: { $0.keyId == keyId })?.address,
            old != address
        else { return }
        if stored.unproven?.address == old { stored.unproven?.address = address }
        if stored.proven?.address == old { stored.proven?.address = address }
        try? save(stored)
    }

    /// Stores what is known about the unproven pairing. When that fails, the next chance makes up for it.
    mutating func remember(wasAnswered: Bool, silentTries: UInt8, of keyId: [UInt8]) {
        guard var stored = try? load(), stored.unproven?.keyId == keyId else { return }
        let before = stored
        stored.unproven?.wasAnswered = wasAnswered
        stored.unproven?.silentTries = silentTries
        if stored != before { try? save(stored) }
    }

    /// This key opens nothing any more. Another one stays.
    mutating func delete(_ keyId: [UInt8], _ now: Duration) {
        switch debt {
        case nil: debt = .keys([keyId])
        case .keys(let ids): debt = .keys(ids.union([keyId]))
        case .everything: break
        }
        pay(now)
    }

    mutating func deleteEverything(_ now: Duration) {
        debt = .everything
        pay(now)
    }

    mutating func tick(_ now: Duration) {
        if owesDeletion, now >= deleteAgainAt { pay(now) }
    }

    /// Deletes what must go. When that fails, or when it can't be read what would be left, it is owed.
    mutating func pay(_ now: Duration) {
        guard owesDeletion else { return }
        do {
            let left = try load()
            if left == StoredPairings() {
                try storage.delete()
                debt = nil
            } else {
                try save(left)
            }
        } catch {
            deleteAgainAt = now + Self.deleteAgainEvery
        }
    }

    /// Only for what `load` gave: it overwrites what must go, so nothing is owed afterwards.
    private mutating func save(_ pairings: StoredPairings) throws {
        try storage.save(pairings)
        debt = nil
    }
}
