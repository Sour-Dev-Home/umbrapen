#if DEBUG
using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Umbrapen.App;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Leak.Tests;

/// <summary>The window's pages, drawn into pictures. No window is ever shown.</summary>
public sealed class PageLeakTests
{
    private const int PageWidth = 384;
    private const int PageHeight = 561;
    private const double LargeText = 1.5;
    private const int QuickPauses = 6;

    /// <summary>One test for all pages, because a process can have only one WPF application.</summary>
    [Fact]
    public void Pages_themes_text_sizes_questions_and_signs_leave_nothing_behind()
    {
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App.App();
                app.InitializeComponent();
                using var desk = new Desk();
                ThePagesThatAreVisible(desk);
                TheSigns(desk);
                // Last: the memory of its pictures goes only much later, which would hide what the others leave.
                ThePagesOfTheWindow(desk);
                Assert.DoesNotContain(true, app.Windows.OfType<Window>().Select(window => window.IsVisible));
                app.Shutdown();
            }
#pragma warning disable CA1031 // It is thrown again on the test's own thread.
            catch (Exception e)
#pragma warning restore CA1031
            {
                problem = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(problem);
    }

    /// <summary>The program's one window, through every page and both themes.</summary>
    private static void ThePagesOfTheWindow(Desk desk)
    {
        var window = new MainWindow(desk.Window);
        var content = (FrameworkElement)window.Content;
        // The last iPad was only just removed, and "Show the code" does nothing in its first half second.
        desk.Later(1_000);
        var key = desk.Allow(desk.Asks());
        // 18 pages each time. Their pictures are 3.9 MB, and a page's texts and shapes are many kilobytes.
        using var growth = Watching(desk, bytesEach: 4_000, nativeBytesEach: 400_000);

        // An even number, so that it always measures in the same theme.
        growth.AssertNone(few: 4, number =>
        {
            Dress(isDark: number % 2 == 1, textScale: number % 2 == 1 ? LargeText : 1);
            Visit(desk, key, () => growth.Watch(Draw(content)));
            Finish();
        });

        Dress(isDark: false, textScale: 1);
        window.IsQuitting = true;
        window.Close();
        desk.Window.Remove(Assert.Single(desk.Window.Devices));
    }

    /// <summary>
    /// The same pages where WPF counts them as visible, so that what follows the pen on them runs. Their window is one
    /// that Windows never shows (HWND_MESSAGE).
    /// </summary>
    private static void ThePagesThatAreVisible(Desk desk)
    {
        var window = new MainWindow(desk.Window);
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        content.DataContext = desk.Window;
        using var root = new HwndSource(new HwndSourceParameters("test") { WindowStyle = 0, ParentWindow = -3 })
        {
            RootVisual = content,
        };
        Assert.True(content.IsVisible);
        var model = desk.Window;
        var pages = new Action[]
        {
            model.OpenPen, model.OpenPenPress, model.OpenPenButtons, model.OpenPenView, model.OpenMeasurements,
            model.OpenDevices, model.OpenReport, model.GoHome,
        };
        // The pencil and the plum move, whatever Windows' own setting is, and in less than their 0.35 s.
        content.Resources[SystemParameters.ClientAreaAnimationKey] = true;
        content.Resources["StateGlide"] = new Duration(TimeSpan.FromMilliseconds(40));
        var key = desk.Allow(desk.Asks());
        model.GoHome();
        content.Measure(new Size(PageWidth, PageHeight));
        content.Arrange(new Rect(0, 0, PageWidth, PageHeight));
        Finish();
        var pencil = All<PencilView>(content).Single(view => view.IsVisible);
        var turnedAround = 0;
        // 8 pages each time. A page that stays is far more than this, and so are its movements.
        using var growth = Watching(desk, bytesEach: 10_000, nativeBytesEach: 200_000);

        // An even number, for as many of both kinds of movement.
        growth.AssertNone(few: 2, number =>
        {
            foreach (var open in pages)
            {
                open();
                LayOut();
            }

            turnedAround += Move(desk, key, pencil, connects: number % 2 == 0, growth.Deadline);
            Finish();
        });

        Assert.NotEqual(0, turnedAround);
        model.Remove(Assert.Single(model.Devices));
        window.IsQuitting = true;
        window.Close();
    }

    /// <summary>
    /// The user pauses and goes on many times. Then an iPad connects and is lost, or the user pauses once more, and
    /// what moves turns around on its way.
    /// </summary>
    /// <returns>How often it did turn around: on a busy PC a way can be over before anybody looks.</returns>
    private static int Move(
        Desk desk, Message.PairingKey key, PencilView pencil, bool connects, CancellationToken deadline)
    {
        var turnedAround = 0;
        // So often that what each movement leaves is more than WPF's own memory goes up and down.
        for (var i = 0; i < QuickPauses; i++)
        {
            Pause(true);
            Pause(false);
        }

        ToItsEnd();
        if (connects)
        {
            using var client = desk.Connect(key);
            Halfway();
            // It sends nothing any more.
            desk.Later(4_000);
            Assert.False(desk.Window.IsConnected);
            // As the port says of every connection that ends, here and in Visit.
            desk.Server.Ended(client);
            // Only the iPad that was paired at the start. One more every other time would be just within the limit.
            Assert.Equal(1, desk.Server.Proofs);
        }
        else
        {
            Pause(true);
            Halfway();
            Pause(false);
        }

        ToItsEnd();
        return turnedAround;

        void Pause(bool isPaused)
        {
            desk.Window.SetPaused(isPaused);
            desk.Refresh();
            LayOut();
        }

        void Halfway()
        {
            var start = pencil.Now;
            Assert.NotEqual(start, PencilPlace.Of(pencil.Pose));
            Until(() => pencil.Now != start);
            turnedAround += pencil.Now == PencilPlace.Of(pencil.Pose) ? 0 : 1;
        }

        void ToItsEnd() => Until(() => pencil.Now == PencilPlace.Of(pencil.Pose));

        void Until(Func<bool> isSo)
        {
            while (!isSo())
            {
                deadline.ThrowIfCancellationRequested();
                Finish();
                Thread.Sleep(1);
            }
        }
    }

    private static IEnumerable<T> All<T>(DependencyObject from)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T one)
                yield return one;
            foreach (var deeper in All<T>(child))
                yield return deeper;
        }
    }

    /// <summary>A new sign for each mirroring. Its window is made, and never shown.</summary>
    private static void TheSigns(Desk desk)
    {
        var here = new SignFacts(true, false, true, false, new PenRegion(0, 0, 10, 10), new PenRegion(0, 0, 10, 10));
        // The sign itself, with its window, is several times this. Windows takes other memory by the megabyte.
        using var growth = Watching(desk, bytesEach: 3_000, nativeBytesEach: 300_000);

        growth.AssertNone(few: 8, _ =>
        {
            var sign = growth.Watch(new MirrorSign(desk.Window, _ => here));
            new WindowInteropHelper(sign).EnsureHandle();
            // What WPF calls once it was drawn: from then on it looks after itself.
            Call(sign, "OnContentRendered", EventArgs.Empty);
            LayOut();
            Call(sign, "Leave");
            Finish();
        });

        static void Call(MirrorSign sign, string name, params object[] arguments) =>
            typeof(MirrorSign).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(sign, arguments);
    }

    /// <summary>Opens every page, asks every question and answers it, and draws what is there each time.</summary>
    private static void Visit(Desk desk, Message.PairingKey key, Action draw)
    {
        var model = desk.Window;
        using var client = desk.Connect(key);
        desk.Later(3_000, client);
        foreach (var open in new Action[]
        {
            model.GoHome, model.OpenDevices, model.OpenPen, model.OpenPenPress, model.OpenPenButtons, model.OpenPenView,
            model.OpenMeasurements, model.OpenReport,
        })
        {
            open();
            draw();
        }

        model.ProblemReport!.Words = "It stopped.";
        Assert.True(model.CopyReport());
        model.CloseReport();
        model.OpenPen();
        model.Pen.ChooseFeel(model.Pen.Feel == PenFeel.Firm ? PenFeel.Normal : PenFeel.Firm);
        draw();
        model.GoHome();

        model.AskToMirror();
        Shows(WindowPage.MirrorQuestion);
        model.AnswerMirroring(show: false);

        model.AddDevice();
        Shows(WindowPage.Code);
        desk.Later(121_000, client);
        Shows(WindowPage.Expired);
        using (var refused = desk.Asks())
        {
            Shows(WindowPage.Question);
            model.Answer(allow: false);
            desk.Server.Ended(refused);
        }

        using (var lost = desk.Asks())
        {
            lost.Send(desk.Server, seq => new Message.Bye(seq, 1));
            desk.Refresh();
            Shows(WindowPage.Failed);
            desk.Server.Ended(lost);
        }

        using (var other = desk.Asks())
        {
            var added = desk.Allow(other);
            Shows(WindowPage.Paired);
            model.GoHome();
            model.Remove(model.Devices.Single(device => device.KeyId.Span.SequenceEqual(added.KeyId.Span)));
        }

        desk.AddOnAPublicNetwork();
        Shows(WindowPage.Home);
        model.SetPaused(true);
        Shows(WindowPage.Home);
        model.SetPaused(false);
        desk.Later(2_000);
        desk.Server.Ended(client);

        void Shows(WindowPage page)
        {
            Assert.Equal(page, model.Page);
            draw();
        }
    }

    private static Growth Watching(Desk desk, double bytesEach, double nativeBytesEach) =>
        new(bytesEach, nativeBytesEach)
        {
            Links = () => Subscribers.Of(
                    desk.Window, desk.Window.Pen, desk.Window.Delay!, desk.Window.ProblemReport!)
                // An iPad that is gone, but that the server was never told of, stays with all its keys.
                + desk.Server.Proofs
                + Application.Current.Resources.MergedDictionaries.Count + Application.Current.Windows.Count + Timers(),
        };

    /// <summary>WPF's timers of this thread that are on.</summary>
    private static int Timers() => ((ICollection)typeof(Dispatcher)
        .GetField("_timers", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(Dispatcher.CurrentDispatcher)!).Count;

    private static void Dress(bool isDark, double textScale)
    {
#pragma warning disable WPF0001 // Setting the theme in code is experimental; the app itself only follows Windows.
        Application.Current.ThemeMode = isDark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        Look.ReadTextScale = () => textScale;
        Look.Refresh();
    }

    private static RenderTargetBitmap Draw(FrameworkElement content)
    {
        content.Measure(new Size(PageWidth, PageHeight));
        content.Arrange(new Rect(0, 0, PageWidth, PageHeight));
        LayOut();
        content.UpdateLayout();
        // At half its size, which takes less time.
        var picture = new RenderTargetBitmap(PageWidth / 2, PageHeight / 2, 48, 48, PixelFormats.Pbgra32);
        picture.Render(content);
        return picture;
    }

    /// <summary>Bindings, templates and layout finish their work here.</summary>
    private static void LayOut() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded);

    /// <summary>And here all that WPF does later. It can wait for a turn of the screen, 60 a second.</summary>
    private static void Finish() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}
#endif
