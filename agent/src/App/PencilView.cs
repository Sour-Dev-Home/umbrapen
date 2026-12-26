using System.Windows;
using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>
/// The pencil that comes down from the top of the page, and its shadow. A new pose moves them there from where they are
/// now. A pose that came while the page was hidden waits until the page is seen again. The numbers are those of the
/// approved picture, 200 wide.
/// </summary>
internal sealed class PencilView : FrameworkElement
{
    public static readonly DependencyProperty PoseProperty = Aim(nameof(Pose), PencilPose.None);

    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(
        nameof(Body), typeof(Brush), typeof(PencilView), Redraws(null));

    public static readonly DependencyProperty TipProperty = Aim<Brush?>(nameof(Tip), null);

    public static readonly DependencyProperty ShadowProperty = Aim<Brush?>(nameof(Shadow), null);

    /// <summary>False: a new pose is there at once.</summary>
    public static readonly DependencyProperty MovesProperty = DependencyProperty.Register(
        nameof(Moves), typeof(bool), typeof(PencilView), new PropertyMetadata(false));

    private static readonly DependencyProperty PartProperty = DependencyProperty.Register(
        "Part", typeof(double), typeof(PencilView), Redraws(1.0));

    private const double PictureWidth = 200;
    private const double Middle = 80;
    private const double HalfWidth = 22;
    private const double HalfTip = 6.8;
    private const double TipHeight = 21;
    private const double ConeHeight = 68;

    // The way of the shadow, from outside the page.
    private static readonly Vector Outside = new(130, -62);

    private readonly Glide _glide;
    private Picture _from;
    private Picture _to;
    private bool _wasSeen;

    public PencilView()
    {
        ClipToBounds = true;
        _glide = new(this, PartProperty, InvalidateVisual);
        IsVisibleChanged += (_, _) => Turn();
    }

    /// <summary>What the pencil says.</summary>
    public PencilPose Pose { get => (PencilPose)GetValue(PoseProperty); set => SetValue(PoseProperty, value); }

    public Brush? Body { get => (Brush?)GetValue(BodyProperty); set => SetValue(BodyProperty, value); }

    public Brush? Tip { get => (Brush?)GetValue(TipProperty); set => SetValue(TipProperty, value); }

    public Brush? Shadow { get => (Brush?)GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }

    public bool Moves { get => (bool)GetValue(MovesProperty); set => SetValue(MovesProperty, value); }

    /// <summary>Where the pencil is now, on its way or at its end.</summary>
    internal PencilPlace Now => OnScreen().Place;

    protected override void OnRender(DrawingContext drawingContext)
    {
        _wasSeen |= IsVisible;
        // Only between two places with room for a pencil, so that it doesn't come and go on the way.
        var (place, tipBrush, shadowBrush) = _from.Place.In(ActualHeight) is null ? _to : OnScreen();
        if (_to.Place.In(ActualHeight) is null || place.In(ActualHeight) is not var (tip, shadowTip, reach))
            return;

        var left = ActualWidth - PictureWidth;
        if (reach > 0)
        {
            // From its own tip up to the right, and out of the page.
            Fill(
                shadowBrush, new Vector(left, shadowTip) + ((1 - reach) * Outside), new(Middle, 0), new(138, -42),
                new(340, -133), new(340, -102), new(154, -14));
        }

        var shoulder = tip - ConeHeight;
        Fill(
            Body, new Vector(left, 0), new(Middle - HalfWidth, 0), new(Middle + HalfWidth, 0),
            new(Middle + HalfWidth, shoulder), new(Middle, tip), new(Middle - HalfWidth, shoulder));
        Fill(
            tipBrush, new Vector(left, tip), new(Middle - HalfTip, -TipHeight), new(Middle + HalfTip, -TipHeight),
            new(Middle, 0));

        void Fill(Brush? brush, Vector at, params ReadOnlySpan<Point> corners)
        {
            var shape = new StreamGeometry();
            using (var pen = shape.Open())
            {
                pen.BeginFigure(corners[0] + at, isFilled: true, isClosed: true);
                foreach (var corner in corners[1..])
                    pen.LineTo(corner + at, isStroked: false, isSmoothJoin: false);
            }

            shape.Freeze();
            drawingContext.DrawGeometry(brush, null, shape);
        }
    }

    private static FrameworkPropertyMetadata Redraws(object? unset) =>
        new(unset, FrameworkPropertyMetadataOptions.AffectsRender);

    // What a picture is made of: a change of it is a new end of the way.
    private static DependencyProperty Aim<T>(string name, T unset) => DependencyProperty.Register(
        name, typeof(T), typeof(PencilView),
        new FrameworkPropertyMetadata(
            unset, FrameworkPropertyMetadataOptions.AffectsRender, (view, _) => ((PencilView)view).Turn()));

    private void Turn()
    {
        if (_wasSeen && !IsVisible)
            return;
        var wanted = new Picture(PencilPlace.Of(Pose), Tip, Shadow);
        if (wanted == _to)
            return;
        (_from, _to) = (OnScreen(), wanted);
        // Into a contrast theme nothing moves: its colours are there at once.
        _glide.Start(Moves && _wasSeen && !Look.IsContrast);
    }

    private Picture OnScreen()
    {
        var part = _glide.Part;
        return part >= 1
            ? _to
            : new(
                PencilPlace.Between(_from.Place, _to.Place, part), Glide.Between(_from.Tip, _to.Tip, part),
                Glide.Between(_from.Shadow, _to.Shadow, part));
    }

    private readonly record struct Picture(PencilPlace Place, Brush? Tip, Brush? Shadow);
}
