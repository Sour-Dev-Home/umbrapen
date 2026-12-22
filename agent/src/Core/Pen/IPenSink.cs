namespace Umbrapen.Core.Pen;

/// <summary>Where pen states go (spec-v0 §6, with the contract every implementation must pass).</summary>
public interface IPenSink : IDisposable
{
    /// <summary>Moves the pen. Values outside their range are limited to it.</summary>
    void Apply(in PenState state);

    /// <summary>Takes the pen away from the screen. Safe to call at any time, and more than once.</summary>
    void Lift();
}
