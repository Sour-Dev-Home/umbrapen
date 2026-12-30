using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>
/// The mouse moves the sign, and nothing else does: whoever holds the iPad must not push it aside. The looks go on
/// meanwhile, because no loop of Windows' own runs the drag.
/// </summary>
internal sealed partial class MirrorSign
{
    /// <summary>Takes the mouse, so that it is heard outside the sign too. A test sets it: nothing hidden gets the mouse.</summary>
    internal Func<bool> TakeMouse { get; set; }

    /// <summary>Whether the mouse holds it.</summary>
    internal bool IsHeld => _move.IsHeld;

    /// <summary>Pressed beside "Stop". False when it wasn't the mouse, or may not have been.</summary>
    /// <param name="pointer">Where, in Windows' pixels.</param>
    /// <param name="isMouse">Whether the message was the mouse's (<see cref="SignWindow.IsTheMouse"/>).</param>
    internal bool Press((int X, int Y) pointer, bool isMouse)
    {
        if (!isMouse || SignWindow.EdgesOf(Handle) is not { } sign)
            return false;
        _move.Press(pointer, (sign.Left, sign.Top), SignWindow.DragDistance());
        return true;
    }

    /// <summary>The pointer moved. When something else than the mouse moved it, the drag is over.</summary>
    internal void Drag((int X, int Y) pointer, bool isMouse)
    {
        if (!_move.IsHeld)
            return;
        if (!isMouse)
            LetGo();
        else if (_move.Follow(pointer))
            Place();
    }

    /// <summary>Let go, or the mouse was taken away: to the nearer edge, if it was dragged.</summary>
    internal void LetGo()
    {
        if (!_move.IsHeld || _isLeaving)
            return;
        var glide = SystemParameters.ClientAreaAnimation ? ((Duration)FindResource("SignGlide")).TimeSpan : default;
        if (_move.LetGo(SignWindow.Room(), _size, NowUs, (long)glide.TotalMicroseconds))
        {
            _file?.Keep(_move.Place);
            // "Stop" may belong at the other end now.
            Arrange(_isOpen);
            CompositionTarget.Rendering -= OnFrame;
            CompositionTarget.Rendering += OnFrame;
        }

        // It says that it lost the mouse, and by then nothing is held.
        Card.ReleaseMouseCapture();
        Place();
    }

    // Pressing and moving ask in the same way.
    private ((int X, int Y) At, bool IsMouse) Pointer(MouseEventArgs e)
    {
        var (at, mark) = SignWindow.Pointer();
        return (at, SignWindow.IsTheMouse(mark, e.StylusDevice is not null, _model.Guard.IsPenInUse()));
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        Place();
        if (!_move.IsGliding)
            CompositionTarget.Rendering -= OnFrame;
    }

    // Not for a pen (OpenOrShrink says why).
    private void OnMouseEnter(object sender, MouseEventArgs e)
    {
        if (Pointer(e).IsMouse)
            OpenOrShrink();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var (at, isMouse) = Pointer(e);
        if (Press(at, isMouse) && !TakeMouse())
            LetGo();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_move.IsHeld)
            return;
        var (at, isMouse) = Pointer(e);
        // Let go of somewhere where nobody told us.
        if (e.LeftButton != MouseButtonState.Pressed)
            LetGo();
        else
            Drag(at, isMouse);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e) => LetGo();

    private void OnMouseLost(object sender, MouseEventArgs e) => LetGo();
}
