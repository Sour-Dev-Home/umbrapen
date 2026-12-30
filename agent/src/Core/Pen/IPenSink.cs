namespace Umbrapen.Core.Pen;

/// <summary>Where pen states go (spec-v0 §6, with the contract every implementation must pass).</summary>
public interface IPenSink : IDisposable
{
    /// <summary>Moves the pen. Values outside their range are limited to it.</summary>
    /// <returns>Whether Windows took the state. Only for measuring: a sink handles a refusal itself.</returns>
    bool Apply(in PenState state);

    /// <summary>Takes the pen away from the screen. Safe to call at any time, and more than once.</summary>
    /// <returns>Whether Windows took it.</returns>
    bool Lift();

    /// <summary>
    /// The pen's monitor has other edges now. Called while the pen is away. After <see cref="IDisposable.Dispose"/> it
    /// does nothing.
    /// </summary>
    void Follow(PenRegion monitor);
}
