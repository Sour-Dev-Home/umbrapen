/// The one connection that counts. Events of an earlier one are nobody's.
struct PCConnection {
    struct Event {
        var number: UInt64
        var what: TransportEvent
    }

    private(set) var transport: (any FrameTransport)?
    private(set) var isOpen = false
    private let opener: any TransportOpener
    private var number: UInt64 = 0

    init(_ opener: any TransportOpener) {
        self.opener = opener
    }

    func isCurrent(_ event: Event) -> Bool { event.number == number && transport != nil }

    mutating func open(_ address: PCAddress, onEvent: @escaping (Event) -> Void) {
        number += 1
        let current = number
        isOpen = false
        transport = opener.open(address) { onEvent(Event(number: current, what: $0)) }
    }

    mutating func opened() {
        isOpen = true
    }

    mutating func closed() {
        transport = nil
        isOpen = false
    }

    mutating func leave() {
        let left = transport
        closed()
        left?.close()
    }
}
