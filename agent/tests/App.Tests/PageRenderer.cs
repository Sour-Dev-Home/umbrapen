using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Umbrapen.App.Tests;

/// <summary>Draws the window's content into a picture, without opening a window. Use it on an STA thread.</summary>
internal sealed class PageRenderer
{
    private const int PageWidth = 400;
    private const int PageHeight = 560;
    private const double Dpi = 144;

    private readonly Border _page;

    public PageRenderer(WindowModel model, int width = PageWidth, int height = PageHeight)
    {
        var window = new MainWindow(model);
        var content = (UIElement)window.Content;
        window.Content = null;
        _page = Page(content, width, height);
        _page.DataContext = model;
    }

    /// <summary>Draws something else that belongs to a window.</summary>
    public PageRenderer(UIElement content) => _page = Page(content, PageWidth, PageHeight);

    private static Border Page(UIElement content, int width, int height)
    {
        var page = new Border { Child = content, Width = width, Height = height };
        page.SetResourceReference(Border.BackgroundProperty, "ApplicationBackgroundBrush");
        return page;
    }

    /// <summary>Whether the last picture's corner was dark.</summary>
    public bool IsDark { get; private set; }

    /// <summary>Saves the page as a PNG beside the tests, and gives the texts on it.</summary>
    public IReadOnlyList<string> Render(string name)
    {
        var size = new Size(_page.Width, _page.Height);
        _page.Measure(size);
        _page.Arrange(new Rect(size));
        // Bindings and templates finish their work here.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        _page.UpdateLayout();

        var picture = new RenderTargetBitmap(
            (int)(size.Width * Dpi / 96), (int)(size.Height * Dpi / 96), Dpi, Dpi, PixelFormats.Pbgra32);
        picture.Render(_page);
        var corner = new byte[4];
        picture.CopyPixels(new Int32Rect(0, 0, 1, 1), corner, corner.Length, 0);
        IsDark = corner[0] < 128;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "pages"));
        using var file = File.Create(Path.Combine(folder.FullName, $"{name}.png"));
        encoder.Save(file);
        return [.. TextsIn(_page)];
    }

    /// <summary>The texts, outside buttons, that are as dark or as light as the page behind them.</summary>
    public IReadOnlyList<string> Unreadable() => [.. UnreadableIn(_page)];

    /// <summary>Where this part ends on the page, after a picture was taken.</summary>
    public double BottomOf(FrameworkElement part) =>
        part.TransformToAncestor(_page).Transform(new Point(0, part.ActualHeight)).Y;

    /// <summary>Where this part is on the page, after a picture was taken.</summary>
    public Rect RectOf(FrameworkElement part) =>
        part.TransformToAncestor(_page).TransformBounds(new Rect(part.RenderSize));

    /// <summary>The visible parts of this kind, after a picture was taken.</summary>
    public IEnumerable<T> All<T>() => AllIn<T>(_page);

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

    private IEnumerable<string> UnreadableIn(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            // Buttons, chosen ones too, pick a text colour for their own background.
            if (child is ButtonBase or UIElement { Visibility: not Visibility.Visible })
                continue;
            if (child is TextBlock { Foreground: SolidColorBrush { Color: var color } } text && color.G < 128 == IsDark)
                yield return text.Text;
            foreach (var inner in UnreadableIn(child))
                yield return inner;
        }
    }

    private static IEnumerable<string> TextsIn(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { Visibility: not Visibility.Visible })
                continue;
            if (child is TextBlock { Text.Length: > 0 } text)
                yield return text.Text;
            foreach (var inner in TextsIn(child))
                yield return inner;
        }
    }
}
