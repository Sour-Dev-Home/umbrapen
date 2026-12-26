using Umbrapen.Injection;

namespace Umbrapen.Leak.Tests;

/// <summary>A pen device that isn't there: it takes everything and moves nothing.</summary>
internal sealed class NoDevice : IPenDevice
{
    public long Taken { get; private set; }

    public int Inject(in PenFrame frame)
    {
        Taken++;
        return 0;
    }

    public void Dispose()
    {
    }
}
