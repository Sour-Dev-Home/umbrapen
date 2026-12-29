#if DEBUG
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Capture;

/// <summary>What the figures say about a picture that was waited for, in development builds only.</summary>
internal sealed partial class ScreenCapture
{
    /// <summary>About the picture that was waited for last.</summary>
    public PictureFacts Facts { get; private set; }

    // What the first one says is about the time before anybody looked.
    partial void MeasureFrame(in FrameInfo info, bool isFirst) => Facts = isFirst ? default : new PictureFacts(
        SystemClock.MicrosAt(info.LastPresentTime), (int)Math.Min(info.AccumulatedFrames, int.MaxValue));

    // Too large when Windows merges areas over pixels that didn't change
    // (docs/raw-sources/ms-desktop-duplication-and-direct3d-copies.md), or when one moved and changed too.
    partial void MeasureChanges(ReadOnlySpan<DesktopRect> dirty, ReadOnlySpan<DesktopMove> moved, PenRegion monitor)
    {
        var pixels = 0.0;
        foreach (var area in dirty)
            pixels += Pixels(area);
        foreach (var move in moved)
            pixels += Pixels(move.To);
        Facts = Facts with { Reported01 = Math.Clamp(pixels / ((long)monitor.Width * monitor.Height), 0, 1) };

        static double Pixels(DesktopRect area) => ((double)area.Right - area.Left) * ((double)area.Bottom - area.Top);
    }

    partial void ForgetFigures() => Facts = default;
}
#endif
