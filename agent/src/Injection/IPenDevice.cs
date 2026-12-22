namespace Umbrapen.Injection;

/// <summary>A pen device in Windows. Disposing it removes the pen. The tests use a fake one.</summary>
internal interface IPenDevice : IDisposable
{
    /// <returns>0, or the Windows error code when the input was refused.</returns>
    int Inject(in PenFrame frame);
}
