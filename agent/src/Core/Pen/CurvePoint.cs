namespace Umbrapen.Core.Pen;

/// <summary>A point that the user put on the pressure curve.</summary>
/// <param name="Along">Where it is between the curve's start (0) and its end (1), so it moves with them.</param>
/// <param name="Up">The pressure 0..1 that the pen gives there.</param>
public readonly record struct CurvePoint(float Along, float Up);
