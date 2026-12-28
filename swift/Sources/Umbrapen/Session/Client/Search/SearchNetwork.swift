/// What the app found when it looked at the iPad's networks, right before a search (docs/find-the-pc-again.md, "Way 2"). Every
/// doubt is `unknown`: only `clear` searches.
public enum SearchNetwork: Sendable, Equatable {
    /// Exactly one Wi-Fi or cable adapter has an IPv4 address and a mask, and the app's rule ignores every other active
    /// interface (docs/find-the-pc-again.md, "With a VPN"). 4 bytes each, the first number first. `router` when it is known.
    case clear(address: [UInt8], mask: [UInt8], router: [UInt8]?)
    case vpn
    case unknown
}

/// How a search ended, or why there was none. The connection's own status comes on its usual way.
public enum SearchEnd: Sendable, Equatable {
    /// The PC is connected, or said, sealed, why it isn't, such as "busy".
    case found
    case notFound
    /// No knock went out because of these.
    case vpn, networkUnknown
    /// The network has more than 254 addresses, too few, a mask that isn't one, or no home addresses.
    case networkUnsuited
    case tooOften
    /// iPadOS refused the local network, or its question is still open. The search counts only if a device was spoken to before.
    case localNetworkRefused
    /// By `stopSearch`, or because the app did something else.
    case stopped
}

public enum KnockAnswer: Sendable {
    case opened
    /// Also for every error.
    case closed
    /// Also while iPadOS still asks.
    case localNetworkRefused
}

/// Tries whether a device listens at an address, without a byte sent to it.
public protocol Knocker {
    /// Begins one bare connection, tied to the adapter that the search was told of, and returns at once. It answers at most once,
    /// and never makes a second connection by itself.
    func knock(at address: PCAddress, onAnswer: @escaping (KnockAnswer) -> Void) -> any Knock
}

public protocol Knock: AnyObject {
    /// Closes the connection, whether it is open or not yet.
    func cancel()
}
