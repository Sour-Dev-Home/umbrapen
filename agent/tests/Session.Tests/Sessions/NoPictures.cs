#if DEBUG
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>For tests of mirroring in which no picture is taken.</summary>
internal sealed class NoPictures : INamedPictureSource
{
    public static string WhatItShows => "Nothing.";

    public bool Draw(long nowUs, out PictureLoss? loss)
    {
        loss = null;
        return false;
    }

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
        throw new InvalidOperationException("No pictures here.");

    public void Clear()
    {
    }

    public void Dispose()
    {
    }
}
#endif
