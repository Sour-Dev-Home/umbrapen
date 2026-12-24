#if DEBUG
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Everything that <see cref="StrokeLog"/> can write: a time, two enums and a count. A stroke's place, pressure, length or
/// anything else of it has no field here, and must never get one.
/// </summary>
/// <param name="At">The PC's local time. Only its seconds are written.</param>
/// <param name="Loss">Why a stroke was lost, or None for a line with the count.</param>
/// <param name="Part">How much of the lost stroke is missing.</param>
/// <param name="FineStrokes">How many strokes of the session were drawn from their start.</param>
internal readonly record struct StrokeLine(DateTime At, StrokeLoss Loss, LostPart Part, int FineStrokes)
{
    public override string ToString()
    {
        var what = Loss == StrokeLoss.None ? FormattableString.Invariant($"fine strokes: {FineStrokes}")
            : Part == LostPart.All ? $"nothing drawn: {Loss}"
            : $"start missing: {Loss}";
        return FormattableString.Invariant($"{At:yyyy-MM-dd HH:mm:ss} {what}");
    }
}
#endif
