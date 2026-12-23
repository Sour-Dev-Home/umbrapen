public enum BarButton: Sendable, Hashable, CaseIterable {
    case eraser, undo, redo
    /// These two change only what the iPad shows, so the app does them.
    case clearLines, fold

    /// The others work without a connection.
    var needsConnection: Bool { self == .undo || self == .redo }
}

/// The presses that are under way, one to a button. Who may press is up to `BarRules`. It follows `listenForBar` in
/// web/src/input/listen.ts.
struct BarPresses {
    private struct Press {
        var id: Int
        var kind: TouchKind
        var isOnButton = true
    }

    private var presses: [BarButton: Press] = [:]

    /// Those that light up: a press is on them now.
    var held: Set<BarButton> { Set(presses.filter { $0.value.isOnButton }.keys) }

    mutating func began(_ button: BarButton, id: Int, kind: TouchKind) {
        presses[button] = Press(id: id, kind: kind)
    }

    /// `button` is what lies under the touch now.
    mutating func moved(id: Int, on button: BarButton?) {
        for (pressed, press) in presses where press.id == id { presses[pressed]?.isOnButton = pressed == button }
    }

    /// The button that this lift presses: the one it went down on.
    mutating func ended(id: Int, on button: BarButton?) -> BarButton? {
        let pressed = button.flatMap { presses[$0]?.id == id ? $0 : nil }
        drop { _, press in press.id == id }
        return pressed
    }

    mutating func cancelled(id: Int) {
        drop { _, press in press.id == id }
    }

    /// The Pencil touches: a finger that is down now is a resting hand.
    mutating func dropFingers() {
        drop { _, press in press.kind == .finger }
    }

    /// Undo and redo can or can't be pressed from now on: a press begun before that is none.
    mutating func connectionChanged() {
        drop { button, _ in button.needsConnection }
    }

    mutating func dropAll() {
        presses = [:]
    }

    private mutating func drop(where isGone: (BarButton, Press) -> Bool) {
        presses = presses.filter { !isGone($0.key, $0.value) }
    }
}
