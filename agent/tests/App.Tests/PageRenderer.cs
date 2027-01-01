using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Umbrapen.App.Tests;

/// <summary>Draws the window's content into a picture, without opening a window. Use it on an STA thread.</summary>
internal sealed class PageRenderer
{
    // The window of 400 x 600, less Windows' own frame and title bar.
    private const int PageWidth = 384;
    private const int PageHeight = 561;
    private const double Dpi = 144;

    // The window of the page before this one. A window belongs to its thread.
    [ThreadStatic]
    private static MainWindow? _before;

    // The file of the picture before this one.
    [ThreadStatic]
    private static Task? _writing;

    private readonly Border _page;
    private bool _isLetGo;

    // Set when the page was taken from a window of its own.
    private MainWindow? _own;
    private WindowModel? _model;

    public PageRenderer(WindowModel model, int width = PageWidth, int height = PageHeight)
    {
        var window = new MainWindow(model);
        var content = (UIElement)window.Content;
        window.Content = null;
        // The program has one window. WPF keeps each one that isn't closed and dresses all of them at every change of
        // theme, so hundreds would take gigabytes and minutes.
        if (_before is { } before)
        {
            before.IsQuitting = true;
            before.Close();
        }

        _before = window;
        (_own, _model) = (window, model);
        _page = Page(content, width, height);
        _page.DataContext = model;
    }

    /// <summary>Draws something else that belongs to a window.</summary>
    public PageRenderer(UIElement content, int width = PageWidth, int height = PageHeight) =>
        _page = Page(content, width, height);

    private static Border Page(UIElement content, int width, int height)
    {
        var page = new Border { Child = content, Width = width, Height = height };
        page.SetResourceReference(Border.BackgroundProperty, "ApplicationBackgroundBrush");
        return page;
    }

    /// <summary>
    /// Puts the page into a window that Windows never shows (HWND_MESSAGE), so that WPF counts its open page as visible.
    /// </summary>
    public HwndSource InHiddenWindow() => new(new HwndSourceParameters("test") { WindowStyle = 0, ParentWindow = -3 })
    {
        RootVisual = _page,
    };

    /// <summary>
    /// For a test that is done with this page. Otherwise the page follows the model for good, and WPF lays it out again
    /// whenever another one is drawn: with hundreds of them that took minutes and gigabytes. From then on it can't be
    /// drawn or judged: an empty page has no faults.
    /// </summary>
    public void LetGo()
    {
        _isLetGo = true;
        _page.DataContext = null;
        _page.Child = null;
        if (_own is { } own)
        {
            // The model would keep every window that was ever made on it, and tell each of them of every change.
            _model!.PropertyChanged -= (PropertyChangedEventHandler)Delegate.CreateDelegate(
                typeof(PropertyChangedEventHandler), own, "OnModelChanged");
        }
    }

    /// <summary>Whether paper was dark in the last picture.</summary>
    public bool IsDark { get; private set; }

    /// <summary>Saves the page as a PNG beside the tests, and gives the texts on it.</summary>
    public IReadOnlyList<string> Render(string name)
    {
        ObjectDisposedException.ThrowIf(_isLetGo, this);
        var size = new Size(_page.Width, _page.Height);
        Arrange();

        var picture = new RenderTargetBitmap(
            (int)(size.Width * Dpi / 96), (int)(size.Height * Dpi / 96), Dpi, Dpi, PixelFormats.Pbgra32);
        picture.Render(_page);
        IsDark = Contrast.Luminance(((SolidColorBrush)_page.FindResource("PaperBrush")).Color) < 0.5;
        // The PNG is made while the next page is laid out. Frozen, another thread may read the picture.
        picture.Freeze();
        WaitForPicture();
        _writing = Task.Run(() => Write(picture, name));
        return [.. All<TextBlock>().Select(t => t.Text).Where(t => t.Length > 0)];
    }

    /// <summary>
    /// Saves the page as a screenshot for the Store, and gives the file: 1920 x 1080, with the page in the middle of a
    /// plain ground. WPF draws it at that size, so nothing is enlarged. Afterwards the page is only good to let go.
    /// </summary>
    public string SaveForStore(string name)
    {
        ObjectDisposedException.ThrowIf(_isLetGo, this);
        const int width = 1920;
        const int height = 1080;
        const double scale = 1.75;
        const double corner = 12;

        _page.Clip = new RectangleGeometry(new Rect(0, 0, _page.Width, _page.Height), corner, corner);
        _page.LayoutTransform = new ScaleTransform(scale, scale);
        _page.HorizontalAlignment = HorizontalAlignment.Center;
        _page.VerticalAlignment = VerticalAlignment.Center;
        var ground = new Border { Child = _page, Width = width, Height = height };
        ground.SetResourceReference(Border.BackgroundProperty, "LineBrush");
        Arrange(ground);

        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(ground);
        WaitForPicture();
        Write(picture, name);
        return Path.Combine(AppContext.BaseDirectory, "pages", $"{name}.png");
    }

    /// <summary>Waits for the last picture's file, and throws what writing it threw.</summary>
    public static void WaitForPicture()
    {
        _writing?.GetAwaiter().GetResult();
        _writing = null;
    }

    private static void Write(BitmapSource picture, string name)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "pages"));
        using var png = new MemoryStream();
        encoder.Save(png);
        Save(png.ToArray(), Path.Combine(folder.FullName, $"{name}.png"));
    }

    /// <summary>A test may draw the same picture again at once, while a virus scanner still reads the first.</summary>
    internal static void Save(byte[] picture, string path)
    {
        using var file = BusyFile.WhenFree(() => File.Create(path));
        file.Write(picture);
    }

    private void Arrange() => Arrange(_page);

    private static void Arrange(FrameworkElement root)
    {
        var size = new Size(root.Width, root.Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        // Bindings and templates finish their work here.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        root.UpdateLayout();
    }

    /// <summary>
    /// The texts with less contrast to what is behind them than WCAG 2 asks for: 4.5, and 3 for large ones. Without
    /// those of a button that can't be pressed now, which it leaves out too.
    /// </summary>
    public IReadOnlyList<string> Unreadable() =>
    [
        .. from text in All<TextBlock>()
           where text is { Text.Length: > 0, IsEnabled: true } && text.Foreground is SolidColorBrush
               // The arrows of a scroll bar, which only show under the mouse.
               && !IsArrow(text)
           let ratio = Contrast.Ratio(((SolidColorBrush)text.Foreground).Color, Behind(text))
           let isLarge = text.FontSize >= 24 || (text.FontSize >= 18.66 && text.FontWeight >= FontWeights.Bold)
           where ratio < (isLarge ? 3 : 4.5)
           select FormattableString.Invariant($"{text.Text}: {ratio:F2}"),
    ];

    /// <summary>
    /// What is wrong with the places on this page: a text that goes over an edge, and a button that isn't whole on the
    /// page although it doesn't scroll with the words.
    /// </summary>
    /// <param name="mainOnly">Only the filled button must be whole: the others may need scrolling to.</param>
    public IReadOnlyList<string> Misplaced(bool mainOnly = false)
    {
        var page = new Rect(-0.5, -0.5, _page.Width + 1, _page.Height + 1);
        return
        [
            .. All<TextBlock>().Where(t => t.Text.Length > 0 && RectOf(t) is var at && (at.Left < 0 || at.Right > page.Right))
                .Select(t => $"text {t.Text} at {RectOf(t)}"),
            .. All<ButtonBase>().Where(b => IsFixed(b) && (!mainOnly || Round.GetIsMain(b)) && !page.Contains(RectOf(b)))
                .Select(b => $"button {(b as ContentControl)?.Content} at {RectOf(b)}"),
        ];
    }

    // A character of an icon font, in the private use area.
    private static bool IsArrow(TextBlock text) => text.Text is [>= '\uE000' and <= '\uF8FF'];

    /// <summary>Whether nothing scrolls this part, or only the part with the page's buttons does.</summary>
    private static bool IsFixed(DependencyObject part)
    {
        for (var at = VisualTreeHelper.GetParent(part); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is ScrollBar or ScrollViewer { Name: not "PART_Foot" })
                return false;
        }

        return true;
    }

    /// <summary>The colour that is drawn behind this part, through what is only partly see-through.</summary>
    private static Color Behind(DependencyObject part)
    {
        var layers = new Stack<Color>();
        for (var at = VisualTreeHelper.GetParent(part); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            var brush = at switch
            {
                Border border => border.Background,
                Panel panel => panel.Background,
                _ => null,
            };
            if (brush is not SolidColorBrush { Color: var colour } || colour.A == 0)
                continue;
            layers.Push(colour);
            if (colour.A == 255)
                break;
        }

        return layers.Aggregate(Contrast.Over);
    }

    /// <summary>Where this part ends on the page, after a picture was taken.</summary>
    public double BottomOf(FrameworkElement part) => RectOf(part).Bottom;

    /// <summary>Where this part is on the page, after a picture was taken.</summary>
    public Rect RectOf(FrameworkElement part) =>
        part.TransformToAncestor(_page).TransformBounds(new Rect(part.RenderSize));

    /// <summary>The visible parts of this kind, after a picture was taken.</summary>
    public IEnumerable<T> All<T>()
    {
        ObjectDisposedException.ThrowIf(_isLetGo, this);
        return AllIn<T>(_page);
    }

    /// <summary>The visible button with this text.</summary>
    public ButtonBase Named(string text) => Assert.Single(All<ButtonBase>(), b => b.Content is string own && own == text);

    private static IEnumerable<T> AllIn<T>(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { Visibility: not Visibility.Visible })
                continue;
            if (child is T found)
                yield return found;
            foreach (var inner in AllIn<T>(child))
                yield return inner;
        }
    }
}
