#if DEBUG
using Umbrapen.Core.Pictures;

namespace Umbrapen.Core.Delay;

/// <summary>
/// What a source knows about the picture that it drew last, for <see cref="MirrorTimings"/>: a time, counts and
/// shares, never a place. Null is what it doesn't know, which is then left out of the figures.
/// </summary>
/// <param name="PresentedUs">When the screen last changed before the picture, on the agent's clock.</param>
/// <param name="Frames">How many of the screen's frames the picture stands for.</param>
/// <param name="Reported01">The share of the monitor that Windows reports as changed.</param>
/// <param name="Tiles">How much differs from the picture before, of the same view.</param>
public readonly record struct PictureFacts(
    long? PresentedUs = null, int? Frames = null, double? Reported01 = null, PictureTiles? Tiles = null);
#endif
