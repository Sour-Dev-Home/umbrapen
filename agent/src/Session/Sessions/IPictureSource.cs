#if DEBUG
using Umbrapen.Core.Delay;
#endif
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Where a mirroring's pictures come from: made up, or the screen (ADR 0016). Made for one agreed monitor and used
/// by one thread, but for <see cref="Clear"/>. Only the screen in a release.
/// </summary>
internal interface IPictureSource : IDisposable
{
    /// <summary>
    /// Waits until there may be something new, for 100 ms at most. False when there isn't, or when the source lost its
    /// access to the screen: <paramref name="loss"/> is as in <see cref="Draw"/>. Meanwhile it holds no picture that
    /// <see cref="Clear"/> can't clear. A source without a wait of its own is asked to draw at once.
    /// </summary>
    bool WaitForChange(out PictureLoss? loss)
    {
        loss = null;
        return true;
    }

    /// <summary>
    /// Makes the picture for this moment. False when nothing changed since the last one, when no view is known, or when
    /// the source lost its access to the screen.
    /// </summary>
    /// <param name="nowUs">The time of the picture.</param>
    /// <param name="loss">
    /// Null while the source has access. Anything else ends the mirroring, whatever the reason, and the source isn't
    /// asked again.
    /// </param>
    bool Draw(long nowUs, out PictureLoss? loss);

    /// <summary>
    /// Compresses what was drawn. False when there is nothing to send. The bytes are good until the next call. A header
    /// that reaches outside the agreed area ends the mirroring, and that picture isn't sent.
    /// </summary>
    bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg);

    /// <summary>
    /// The same for only what changed since the last picture of this view that was <see cref="Sealed"/> (ADR 0023). False when
    /// a whole one must go. Asked only for a client that takes tiles and has a canvas.
    /// </summary>
    /// <param name="picture">The header that a whole one would have.</param>
    /// <param name="pieces">Where they lie and how long they are.</param>
    /// <param name="data">Their JPEGs, one after another.</param>
    bool TryCompressTiles(
        out PictureHeader picture, out ReadOnlyMemory<TilePiece> pieces, out ReadOnlyMemory<byte> data)
    {
        (picture, pieces, data) = (default, default, default);
        return false;
    }

    /// <summary>
    /// What was compressed last, whole or in tiles, was sealed. Or it wasn't, or the iPad may have no canvas any more: then the
    /// next one is whole, and it is there at the next <see cref="WaitForChange"/>. Never about a backdrop.
    /// </summary>
    void Sealed(bool isSealed)
    {
    }

    /// <summary>Whether what was drawn last is of the view that the iPad covers now. It must not wait.</summary>
    bool ShowsPresentView => true;

#if DEBUG
    /// <summary>For the figures: what it knows about the picture that <see cref="Draw"/> made last.</summary>
    PictureFacts Facts => default;

    /// <summary>For the figures: whether the last <see cref="Draw"/> knew the view. Without one there is no picture.</summary>
    bool KnowsView => true;
#endif

    /// <summary>
    /// Whether there is a backdrop to make, for what a moving view uncovers before its own picture is there. Never
    /// anything but none before a picture of the view was made. It must not wait.
    /// </summary>
    BackdropNeed Backdrop => BackdropNeed.None;

    /// <summary>
    /// Makes a small picture of the whole agreed area as the last <see cref="Draw"/> saw it, so it is never newer than
    /// the last picture of the view. For <see cref="TryCompress"/>'s rules; the view in its header is 0.
    /// </summary>
    bool TryMakeBackdrop(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        (picture, jpeg) = (default, default);
        return false;
    }

    /// <summary>
    /// Looks again at all of the last picture of the screen, when that is due, so that nothing old stays (ADR 0023). It makes
    /// no picture: what it finds is there at the next <see cref="WaitForChange"/>. Asked in every turn, also while no
    /// picture may be made.
    /// </summary>
    /// <param name="nowUs">The time, on the clock of <see cref="Draw"/>.</param>
    /// <param name="loss">As in <see cref="Draw"/>.</param>
    /// <returns>Null when it wasn't due, or else, for the figures, whether something had changed that Windows hadn't named.</returns>
    bool? CatchUp(long nowUs, out PictureLoss? loss)
    {
        loss = null;
        return null;
    }

    /// <summary>
    /// Leaves nothing of a picture in the source's own memory. From any thread and more than once, also while
    /// <see cref="WaitForChange"/> hangs and after the end, but never during the other calls. What it has on the graphics card
    /// goes as soon as that wait returns, because only the thread that waits may use the card.
    /// </summary>
    void Clear();
}

/// <summary>
/// A source that mirroring can be turned on with: it has to say what it shows, before one is made. So the question
/// can't promise made-up pictures for one that captures the screen. Apart from <see cref="IPictureSource"/>, because
/// C# takes no interface with such a member as a type argument.
/// </summary>
internal interface INamedPictureSource : IPictureSource
{
    /// <summary>
    /// The first text of the question on the PC. It also has to say that whoever holds the iPad can control this PC:
    /// the question says that nowhere else.
    /// </summary>
    static abstract string WhatItShows { get; }

    /// <summary>
    /// The last call on a thread that made pictures, after every source there was disposed: lets go of what they left
    /// with the thread. None is made there again.
    /// </summary>
    static virtual void EndThread()
    {
    }
}
