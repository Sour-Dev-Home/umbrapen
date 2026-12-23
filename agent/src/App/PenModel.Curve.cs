using System.Windows.Media;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The pressure curve on the pen page. Soft, Normal and Firm are starting points: a change makes the feel "Custom". Like
/// a frame, a curve that is being dragged counts when it is let go.
/// </summary>
internal sealed partial class PenModel
{
    public const string CustomHelp = "The curve you made below.";

    public const double MaxStartPercent = 100 * PressureCurve.MaxStart;
    public const double MinEndPercent = 35;

    private readonly Func<float?>? _pressing;

    // The curve the user made, which a drag may not have applied yet.
    private PressureCurve? _custom;

    private CurvePart? _curveDrag;
    private bool _isShowingCurve;

    public bool IsCustom { get => Feel == PenFeel.Custom; set => Switch(PenFeel.Custom, value); }

    /// <summary>The curve in the picture, which a drag may not have applied yet.</summary>
    public PressureCurve Curve => Shown.Curve;

    /// <summary>The picture on the Custom button: what choosing it gives.</summary>
    public PointCollection CustomPoints => CurveDrawing.Points(_custom ?? Curve);

    public string CurveText =>
        $"A press half as hard as the hardest gives {Percent(Curve.Apply(0.5f))}% of the pressure.";

    public string StartText => Curve.Start == 0
        ? "Every touch draws."
        : $"Draws when pressed harder than {Percent(Curve.Start)}% of the hardest press.";

    public string EndText => Curve.End == 1
        ? "Full pressure at the hardest press."
        : $"Full pressure from {Percent(Curve.End)}% of the hardest press.";

    /// <summary>The pressure up to which the pen doesn't draw, in percent of the hardest press.</summary>
    public double StartPercent
    {
        get => InPercent(Curve.Start);
        set => SetEnd(
            CurvePart.Start, Curve with { Start = (float)(Math.Clamp(value, 0, MaxStartPercent) / 100) },
            nameof(StartPercent));
    }

    /// <summary>The pressure that gives full pressure, in percent of the hardest press.</summary>
    public double EndPercent
    {
        get => InPercent(Curve.End);
        set => SetEnd(
            CurvePart.End, Curve with { End = (float)(Math.Clamp(value, MinEndPercent, 100) / 100) },
            nameof(EndPercent));
    }

    /// <summary>Whether a point or one of the line's ends is being dragged.</summary>
    public bool IsDraggingCurve => _curveDrag is not null;

    /// <summary>
    /// Whether the user is moving the line itself, by a drag or step by step. It then follows without a glide, like the
    /// frame.
    /// </summary>
    public bool IsCurveHeld => IsDraggingCurve || _isShowingCurve;

    /// <summary>How hard the Pencil presses now, 0..1, or NaN when it doesn't touch. Only shown, never saved.</summary>
    public double Pressing { get; private set; } = double.NaN;

    /// <summary>Reads the pressure again. Called many times a second while the page is on the screen.</summary>
    public void RefreshPressing()
    {
        var pressing = _pressing?.Invoke() ?? double.NaN;
        // Not ==, which says that NaN differs from itself.
        if (pressing.Equals(Pressing))
            return;
        Pressing = pressing;
        Changed(nameof(Pressing));
    }

    /// <summary>A drag begins. What was chosen before it counts, whatever becomes of the drag.</summary>
    /// <param name="part">
    /// What is dragged. The ends then move through their own properties. A point is held with <see cref="HoldLine"/> or
    /// <see cref="HoldPoint"/>.
    /// </param>
    /// <returns>False when the iPad's pen may have pressed, and nothing began.</returns>
    public bool BeginCurveDrag(CurvePart part)
    {
        if (!MayChange())
            return false;
        Commit();
        _curveDrag = part;
        Changed(nameof(IsDraggingCurve), nameof(IsCurveHeld));
        return true;
    }

    /// <summary>Applies where the drag went, or puts the curve back. Nothing without a drag.</summary>
    public void EndCurveDrag(bool keep)
    {
        if (!IsDraggingCurve)
            return;
        _curveDrag = null;
        Changed(nameof(IsDraggingCurve), nameof(IsCurveHeld));
        var selectedBefore = _selectedBeforeAdding;
        _selectedBeforeAdding = null;
        if (keep)
        {
            Commit();
            return;
        }

        // The new point goes, and its number would now be another one's: Delete would remove that.
        SelectedPoint = selectedBefore ?? SelectedPoint;
        (Feel, _custom) = (_applied.Feel, _applied.Custom);
        ShowFeel();
    }

    // Two decimals: a float's own rounding isn't the user's.
    private static double InPercent(float fraction) => Math.Round(fraction * 100d, 2);

    private void SetEnd(CurvePart part, PressureCurve curve, string property)
    {
        // Also false for NaN, which a screen reader could send.
        if (!curve.IsValid || curve == Curve)
            return;
        // A drag that the user began may finish. Another control may be the iPad's pen.
        if (_curveDrag != part)
        {
            if (!MayChange())
            {
                // The slider that was moved shows its own value, so it is read again.
                Changed(property);
                return;
            }

            EndCurveDrag(keep: true);
        }

        ShowCurve(curve);
        if (!IsDraggingCurve)
            Commit();
    }

    private void ShowCurve(PressureCurve curve)
    {
        if (curve == Curve)
            return;
        (Feel, _custom) = (PenFeel.Custom, curve);
        _isShowingCurve = true;
        Changed(nameof(IsCurveHeld));
        ShowFeel();
        _isShowingCurve = false;
        Changed(nameof(IsCurveHeld));
    }
}
