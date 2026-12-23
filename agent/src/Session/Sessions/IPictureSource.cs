#if DEBUG
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Where a mirroring's pictures come from. Made for one agreed drawing area and used by one thread. In development
/// builds only, and today only made-up pictures: nothing looks at the screen (ADR 0016, before step 4).
/// </summary>
internal interface IPictureSource : IDisposable
{
    /// <summary>
    /// Makes the picture for this moment. False when nothing changed since the last one, or when the source lost its
    /// access to the screen.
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
}

/// <summary>
/// A source that mirroring can be turned on with: it has to say what it shows, before one is made. So the question
/// can't promise made-up pictures for one that captures the screen. Apart from <see cref="IPictureSource"/>, because
/// C# takes no interface with such a member as a type argument.
/// </summary>
internal interface INamedPictureSource : IPictureSource
{
    /// <summary>A sentence for the question on the PC.</summary>
    static abstract string WhatItShows { get; }
}
#endif
