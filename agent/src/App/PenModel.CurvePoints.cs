using System.Collections.ObjectModel;
using System.Windows.Input;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>The points on the pressure curve: added, dragged, moved with the keys and removed.</summary>
internal sealed partial class PenModel
{
    // What one press of an arrow key moves a point, as a part of the curve's width or height.
    private const float PointKeyStep = 0.02f;

    // The point that is dragged, as it was taken hold of. The Tab key can select another one meanwhile.
    private int _heldIndex;
    private CurvePoint _heldPoint;

    // What was selected before this drag added a point, or null when it added none.
    private int? _selectedBeforeAdding;

    /// <summary>The points on the line, from left to right.</summary>
    public ObservableCollection<CurveHandle> Handles { get; } = [];

    /// <summary>The number of the point that the keys act on, or -1.</summary>
    public int SelectedPoint { get; private set; } = -1;

    /// <summary>How to add and remove points.</summary>
    public string PointHint => Handles.Count < PressureCurve.MaxPoints
        ? "Drag the line to add a point. To remove one, right-click it or press Delete."
        : $"All {PressureCurve.MaxPoints} points are in use. To remove one, right-click it or press Delete.";

    /// <summary>
    /// The line is pressed: a drag begins with a new point there, or with the nearest one when no other fits.
    /// </summary>
    /// <param name="at01">How far from the picture's left.</param>
    public void HoldLine(double at01)
    {
        if (!BeginCurveDrag(CurvePart.Point))
            return;
        var along = ((float)at01 - Curve.Start) / (Curve.End - Curve.Start);
        if (Curve.TryAddPoint(along, out var added, out var index))
        {
            _selectedBeforeAdding = SelectedPoint;
            ShowCurve(added);
        }
        else
        {
            index = Nearest((float)at01);
        }

        Hold(index);
    }

    /// <summary>A point is pressed: a drag begins with it.</summary>
    public void HoldPoint(int index)
    {
        if (BeginCurveDrag(CurvePart.Point))
            Hold(index);
    }

    /// <summary>Moves the held point, in parts of the picture from where it was taken hold of.</summary>
    public void PullPoint(double right01, double up01) => PullPoint(_heldPoint, right01, up01);

    /// <summary>Moves the held point, in parts of the picture from where it is now.</summary>
    public void PullPointOn(double right01, double up01)
    {
        if (_curveDrag == CurvePart.Point)
            PullPoint(Curve.Points![_heldIndex], right01, up01);
    }

    /// <summary>Makes this the point that the keys act on.</summary>
    public void SelectPoint(int index)
    {
        SelectedPoint = index;
        ShowHandles();
    }

    /// <summary>Takes a point away. Not during a drag.</summary>
    public void RemovePoint(int index)
    {
        if (IsDraggingCurve || !MayChange())
            return;
        // The next one, so that Delete can be pressed again.
        SelectedPoint = Math.Min(index, Handles.Count - 2);
        ShowCurve(Curve.RemovePoint(index));
        Commit();
    }

    /// <summary>
    /// Enter or Insert adds a point, an arrow moves the selected one and Delete removes it. False for any other key.
    /// <see cref="Commit"/> applies a move.
    /// </summary>
    public bool CurveKey(Key key)
    {
        var (right, up) = key switch
        {
            Key.Left => (-PointKeyStep, 0f),
            Key.Right => (PointKeyStep, 0f),
            Key.Up => (0f, PointKeyStep),
            Key.Down => (0f, -PointKeyStep),
            _ => (0f, 0f),
        };
        var adds = key is Key.Enter or Key.Insert;
        if (!adds && (SelectedPoint < 0 || (key != Key.Delete && (right, up) == (0, 0))))
            return false;
        // Taken all the same, so that a refused arrow doesn't scroll the page.
        if (IsDraggingCurve || !MayChange())
            return true;
        if (adds)
        {
            AddPoint();
        }
        else if (key == Key.Delete)
        {
            RemovePoint(SelectedPoint);
        }
        else
        {
            var point = Curve.Points![SelectedPoint];
            ShowCurve(Curve.MovePoint(SelectedPoint, point.Along + right, point.Up + up));
        }

        return true;
    }

    // In the middle of the widest gap that has room.
    private void AddPoint()
    {
        CurvePoint[] places = [default, .. Curve.Points is { } points ? points.AsSpan() : [], new(1, 1)];
        foreach (var (left, right) in places.Zip(places.Skip(1)).OrderByDescending(p => p.Second.Along - p.First.Along))
        {
            if (!Curve.TryAddPoint((left.Along + right.Along) / 2, out var added, out var index))
                continue;
            ShowCurve(added);
            SelectPoint(index);
            Commit();
            return;
        }
    }

    private void Hold(int index)
    {
        (_heldIndex, _heldPoint) = (index, Curve.Points![index]);
        SelectPoint(index);
    }

    private void PullPoint(CurvePoint from, double right01, double up01)
    {
        if (_curveDrag != CurvePart.Point)
            return;
        var along = from.Along + ((float)right01 / (Curve.End - Curve.Start));
        ShowCurve(Curve.MovePoint(_heldIndex, along, from.Up + (float)up01));
    }

    // Along the line: it only ever rises, so that is as far as it goes right and up together.
    private int Nearest(float at01)
    {
        var up = Curve.Apply(at01);
        return Handles.MinBy(h => Math.Abs(h.Right - at01) + Math.Abs(h.Up - up))!.Index;
    }

    private void ShowHandles()
    {
        var points = Curve.Points;
        var count = points?.Count ?? 0;
        if (SelectedPoint >= count)
            SelectedPoint = -1;
        while (Handles.Count > count)
            Handles.RemoveAt(Handles.Count - 1);
        for (var i = 0; i < count; i++)
        {
            if (i == Handles.Count)
                Handles.Add(new CurveHandle(i));
            var pressure = Curve.Start + (points![i].Along * (Curve.End - Curve.Start));
            Handles[i].Show(
                pressure, points[i].Up, i == SelectedPoint,
                $"Point {i + 1} of {count}: a press of {Percent(pressure)}% gives {Percent(points[i].Up)}% pressure");
        }

        Changed(nameof(SelectedPoint), nameof(PointHint));
    }
}
