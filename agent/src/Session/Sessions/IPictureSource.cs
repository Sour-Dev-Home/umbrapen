#if DEBUG
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Where a mirroring's pictures come from. Used by one thread. In development builds only, and today only made-up
/// pictures: nothing looks at the screen (ADR 0016, step 2).
/// </summary>
internal interface IPictureSource : IDisposable
{
    /// <summary>Makes the picture for this moment. False when nothing changed since the last one.</summary>
    bool Draw(long nowUs);

    /// <summary>
    /// Compresses what was drawn. False when there is nothing to send. The bytes are good until the next call.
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
