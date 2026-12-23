extension ShownView {
    /// Where a place of the monitor lies on the surface while this view shows, in fractions of the surface from its top left
    /// corner; below 0 or above 1 for one outside. The view is as large as it fits, in the middle, as the PC maps the pen
    /// (spec-v0 §5, "The view"). Nil when the view or the surface has no size.
    public func place(ofPixelX x: Double, y: Double, on surface: SurfaceSize) -> (x: Double, y: Double)? {
        guard surface.isUsable, view.left < view.right, view.top < view.bottom else { return nil }
        let (width, height) = (Double(surface.widthPt), Double(surface.heightPt))
        let (left, top) = (Double(view.left), Double(view.top))
        let (across, down) = (Double(view.right) - left, Double(view.bottom) - top)
        /// Points of the surface to a pixel of the monitor.
        let scale = min(width / across, height / down)
        return (0.5 + (x - left - across / 2) * scale / width, 0.5 + (y - top - down / 2) * scale / height)
    }
}
