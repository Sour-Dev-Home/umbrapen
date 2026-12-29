#if DEBUG
using Umbrapen.Core.Delay;

namespace Umbrapen.App;

/// <summary>What the figures say about a picture of the screen, in development builds only.</summary>
internal sealed partial class ScreenPictures
{
    public PictureFacts Facts { get; private set; }

    partial void MeasureFrame(bool isRead) => Facts = isRead ? _capture.Facts : default;

    partial void MeasureTiles() => Facts = Facts with { Tiles = _shrinker.TakeTiles() };

    partial void ForgetFigures() => Facts = default;
}
#endif
