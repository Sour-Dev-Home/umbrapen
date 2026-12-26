using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Umbrapen.App;

/// <summary>
/// The way from one state of the connection to the next. A new one may start on the way: who uses it keeps what was on
/// the screen at that moment.
/// </summary>
/// <param name="view">What moves.</param>
/// <param name="part">Its property for the part of the way, which is 1 when nothing moves.</param>
/// <param name="draw">Draws what is on the screen now.</param>
internal sealed class Glide(FrameworkElement view, DependencyProperty part, Action draw)
{
    // WPF starts an animation with its next frame. Until then the property still says 1.
    private DoubleAnimation? _unstarted;

    /// <summary>How far it is, 0 to 1.</summary>
    public double Part
    {
        get
        {
            var now = (double)view.GetValue(part);
            if (now < 1)
                _unstarted = null;
            return _unstarted is null ? now : 0;
        }
    }

    /// <summary>A colour on the way, or the end where one of them is no plain colour.</summary>
    public static Brush? Between(Brush? from, Brush? to, double part)
    {
        if (part >= 1 || from == to || from is not SolidColorBrush { Color: var a } || to is not SolidColorBrush { Color: var b })
            return to;
        var mixed = new SolidColorBrush(Color.FromArgb(Mix(a.A, b.A), Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B)));
        mixed.Freeze();
        return mixed;

        byte Mix(byte x, byte y) => (byte)Math.Round(x + (part * (y - x)));
    }

    /// <summary>Goes the whole way again, or is at its end at once.</summary>
    public void Start(bool moves)
    {
        var way = !moves ? null : new DoubleAnimation(0, 1, (Duration)view.FindResource("StateGlide"))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop,
        };
        _unstarted = way;
        if (way is not null)
        {
            // When the PC was too busy for a single frame on the way.
            way.Completed += (_, _) =>
            {
                if (_unstarted != way)
                    return;
                _unstarted = null;
                draw();
            };
        }

        // Without this line the property would keep the last way's value until the next frame.
        view.BeginAnimation(part, null);
        if (way is not null)
            view.BeginAnimation(part, way);
        draw();
    }
}
