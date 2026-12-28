/// What fingers may do on this iPad, as its user chose (ADR 0014, "The iPad's own switches"). All on until they turn one
/// off. The PC has switches for the same, and both must allow it.
public struct FingerSwitches: Sendable, Equatable {
    /// A tap of two fingers undoes, one of three redoes. The bar's buttons do it either way.
    public var undoAndRedo: Bool
    /// One finger moves the view. With the tool "Move" on it does so either way, because the tool was chosen on purpose.
    public var moveWithOne: Bool
    /// Two fingers zoom and move the view. The bar's zoom buttons do it either way.
    public var zoomAndMoveWithTwo: Bool

    public init(undoAndRedo: Bool = true, moveWithOne: Bool = true, zoomAndMoveWithTwo: Bool = true) {
        self.undoAndRedo = undoAndRedo
        self.moveWithOne = moveWithOne
        self.zoomAndMoveWithTwo = zoomAndMoveWithTwo
    }
}
