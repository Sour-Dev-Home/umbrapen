using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>
/// The sign that gives way (ADR 0016), with its real window, which nothing ever shows, and the made-up clock. How it
/// feels under a mouse is checked by hand (agent/README.md).
/// </summary>
public sealed partial class WindowModelTests
{
    private const string Sees = "iPad sees this screen.";
    // Not only "Paused", which the window says when the pen is off: here a touch still brings the picture back.
    private const string Paused = "Picture paused. A touch on the iPad shows this screen again.";
    private const string LostPaused =
        "iPad lost while paused. If it is back within a minute, a touch on it shows this screen again.";

    private string SignPath => Path.Combine(_folder, "sign.json");

    private void TheSignGivesWay()
    {
        DrawsTheSign(MirrorsAnew());
        // The clock jumped for the pictures, which cost the connection.
        var client = MirrorsAnew();
        ShrinksAndOpens(client);
        MovesByTheMouseOnly(client);
        OneTapOfThePenStops(client);
        StandsWhereItWasPut(client);
        IsMissedInEachForm(client);
        IsAsNarrowAsItAsks(client);
    }

    private void ShrinksAndOpens(TestClient client)
    {
        AgreeAgain(client);
        var sign = new SignInTest(this);
        var open = sign.Edges;
        Assert.True(sign.Window.IsOpen);
        // Never seen in another size or place first.
        Assert.Equal(open, sign.First);
        Assert.Equal((SignWindow.Room()!.Value.Top, "Stop (Ctrl+Alt+P)"), (open.Top, sign.Stop.Content));

        Goes(4_900);
        Assert.True(sign.Window.IsOpen);
        Goes(100);

        // The icon and "Stop", at the end where "Stop" was. The words are in the names.
        Assert.False(sign.Window.IsOpen);
        var small = sign.Edges;
        Assert.InRange(small.Width, 40, open.Width / 2);
        Assert.InRange(small.Height, 20, open.Height);
        Assert.Equal((open.Left + open.Width, open.Top), (small.Left + small.Width, small.Top));
        Assert.Equal(("Stop", Sees), (sign.Stop.Content, AutomationProperties.GetName(sign.Mark)));
        // A tooltip would be a window that captures show.
        Assert.Null(((FrameworkElement)sign.Window.Content).ToolTip);
        Assert.Equal("Stop (Ctrl+Alt+P)", AutomationProperties.GetName(sign.Stop));
        Assert.Equal(Sees, AutomationProperties.GetName(sign.Window));
        Assert.Equal(Visibility.Visible, sign.Mark.Visibility);

        sign.IsPointedAt = true;
        Goes(100);
        Assert.Equal((true, open), (sign.Window.IsOpen, sign.Edges));
        Goes(20_000);
        sign.IsPointedAt = false;
        Goes(900);
        Assert.True(sign.Window.IsOpen);
        Goes(100);
        Assert.Equal((false, small), (sign.Window.IsOpen, sign.Edges));

        // Other words open it at once, not only at the next look.
        Say(Paused);
        Assert.True(sign.Window.IsOpen);
        Assert.InRange(sign.Edges.Width, open.Width + 1, 5_000);
        // The next look brings the first ones again, for their own five seconds.
        Goes(5_000);
        Assert.Equal((true, open), (sign.Window.IsOpen, sign.Edges));
        Goes(100);
        Assert.False(sign.Window.IsOpen);

        Assert.True(_window.IsMirroring);
        Assert.Null(_window.Notice);
        sign.End();

        void Goes(long ms) => Pass(client, ms, sign);
    }

    private void MovesByTheMouseOnly(TestClient client)
    {
        AgreeAgain(client);
        var file = new SignFile(SignPath, run: work => work());
        var sign = new SignInTest(this, file);
        var before = sign.Edges;
        var room = SignWindow.Room()!.Value;
        var (x, y) = (before.Left + 20, before.Top + 10);

        // WPF's own event, with Windows' mark for a pen, for a finger, and for none of them. The last but one is the
        // iPad's pen, if Windows gave it no mark.
        foreach (var (mark, isPenLately, takes) in new[]
        {
            (0xFF51_5702, false, false), (0xFF51_5782, false, false), (0, true, false), (0L, false, true),
        })
        {
            _world.LastInputUs = isPenLately ? _world.NowMicros : null;
            sign.PressWith((nint)mark);
            Assert.True(takes == sign.Window.IsHeld, $"{mark:X} {isPenLately}");
            sign.Window.LetGo();
        }

        Assert.False(sign.Window.Press((x, y), isMouse: false));
        sign.Window.Drag((x, y + 500), isMouse: true);
        Assert.Equal(before, sign.Edges);

        // A click that is no drag.
        Assert.True(sign.Window.Press((x, y), isMouse: true));
        sign.Window.Drag((x + 1, y), isMouse: true);
        sign.Window.LetGo();
        Assert.Equal(before, sign.Edges);
        Assert.False(File.Exists(SignPath));

        // It follows the mouse, stays open meanwhile, and each look finds it where it belongs.
        Assert.True(sign.Window.Press((x, y), isMouse: true));
        var down = room.Height * 2 / 3 / 60;
        for (var step = 1; step <= 60; step++)
        {
            sign.Window.Drag((x - (3 * step), y + (down * step)), isMouse: true);
            Assert.Equal((before.Left - (3 * step), before.Top + (down * step)), (sign.Edges.Left, sign.Edges.Top));
            Pass(client, 100, sign);
        }

        Assert.True(sign.Window.IsOpen);

        // The iPad's pen comes: it can neither take the sign along nor hold it up. WPF's own event can't show this here,
        // because no button of the real mouse is down.
        sign.Window.Drag((x, y + 5), isMouse: false);
        Assert.Equal(before.Left - 180, sign.Settled().Left);
        Assert.Equal(room.Top + room.Height, sign.Edges.Top + sign.Edges.Height);
        Pass(client, 2_000, sign);

        // "Stop" is at the left end now, because the sign stands in the left half. It is small and open there.
        Assert.False(file.Place.KeepsRightEnd);
        Assert.Equal(file.Place, new SignFile(SignPath).Place);
        var open = sign.Edges;
        Pass(client, 5_000, sign);
        Assert.False(sign.Window.IsOpen);
        Assert.Equal((open.Left, open.Top + open.Height), (sign.Edges.Left, sign.Edges.Top + sign.Edges.Height));

        Assert.True(_window.IsMirroring);
        Assert.Null(_window.Notice);
        sign.End();
    }

    private void StandsWhereItWasPut(TestClient client)
    {
        var room = SignWindow.Room()!.Value;
        AgreeAgain(client);
        var file = new SignFile(SignPath, run: work => work());
        Assert.True(file.Place.IsAtBottom);
        var sign = new SignInTest(this, file);
        Assert.Equal(room.Top + room.Height, sign.Edges.Top + sign.Edges.Height);

        // To the right edge, where it has no room to grow but to the left.
        var from = (X: sign.Edges.Left + 20, Y: sign.Edges.Top + 10);
        Assert.True(sign.Window.Press(from, isMouse: true));
        sign.Window.Drag((from.X + 20_000, from.Y - 20_000), isMouse: true);
        sign.Window.LetGo();
        Assert.Equal((room.Left + room.Width, room.Top), (sign.Settled().Left + sign.Edges.Width, sign.Edges.Top));
        sign.Moves.Clear();
        for (var i = 0; i < 3; i++)
        {
            Pass(client, 6_000, sign);
            Assert.False(sign.Window.IsOpen);
            Say(LostPaused);
            Assert.True(sign.Window.IsOpen);
        }

        // Not for a moment did a part of it lie outside, on another monitor.
        Assert.NotEmpty(sign.Moves);
        Assert.All(sign.Moves, at => Assert.True(room.Contains(at), $"{at}"));

        // Another scaling: Windows makes it larger where it stands, so over the edge. The look right after that isn't
        // fooled, and it is whole at its place again.
        Pass(client, 6_000, sign);
        var place = sign.Edges;
        var usual = VisualTreeHelper.GetDpi(sign.Window).DpiScaleX;
        foreach (var scale in new[] { 1, 1.25, 1.5, 2, usual })
        {
            var larger = new Edges(place.Left, place.Top, place.Left + (place.Width * 3), place.Top + (place.Height * 3));
            var dpi = (int)(scale * 96);
            _ = SendMessage(sign.Handle, 0x02E0, (dpi << 16) | dpi, ref larger);
            // This program has one scaling for all monitors, unlike Umbrapen, so WPF leaves both to the test.
            VisualTreeHelper.SetRootDpi(sign.Window, new DpiScale(scale, scale));
            Assert.True(SetWindowPos(sign.Handle, 0, larger.Left, larger.Top, place.Width * 3, place.Height * 3, 0x0004 | 0x0010));
            sign.Window.Tick();
            Assert.True(_window.IsMirroring, _window.Notice);
            Assert.Equal((room.Left + room.Width, room.Top), (sign.Edges.Left + sign.Edges.Width, sign.Edges.Top));
            Assert.InRange(sign.Edges.Width, (place.Width / usual * scale) - 4, (place.Width / usual * scale) + 4);
            Assert.Equal(sign.Asked, sign.Edges);
        }

        // Another program moves it once: it is put back, and nothing ends.
        Drain();
        Pass(client, 6_000, sign);
        Assert.Equal(place, sign.Edges);
        Push();
        Pass(client, 100, sign);
        Assert.Equal((place, true), (sign.Edges, _window.IsMirroring));
        // One that does it again and again ends it.
        for (var i = 0; i < 6; i++)
        {
            Push();
            Pass(client, 100, sign);
        }

        Assert.False(_window.IsMirroring);
        Assert.Contains("didn't stay in its place", _window.Notice, StringComparison.Ordinal);
        sign.End();

        void Push() => Assert.True(SetWindowPos(sign.Handle, 0, room.Left + 50, room.Top + 90, 0, 0, 0x0001 | 0x0004 | 0x0010));
    }

    /// <summary>
    /// Windows has a least width for some windows, and the small sign is narrower than that. It must get the size that it
    /// asks for, or each look would find it in another one. This window gets it, and one with an edge for sizing doesn't.
    /// </summary>
    private void IsAsNarrowAsItAsks(TestClient client)
    {
        // Without scaling, and with the PC's own, as Umbrapen runs (app.manifest): DPI_AWARENESS_CONTEXT_UNAWARE and
        // _PER_MONITOR_AWARE_V2, windef.h.
        foreach (var awareness in new nint[] { -1, -4 })
        {
            var before = SetThreadDpiAwarenessContext(awareness);
            Assert.NotEqual(0, before);
            try
            {
                AgreeAgain(client);
                var sign = new SignInTest(this);
                Assert.Equal(sign.Asked, sign.Edges);
                Pass(client, 5_000, sign);
                Assert.False(sign.Window.IsOpen);
                Assert.Equal(sign.Asked, sign.Edges);
                var dpi = GetDpiForWindow(sign.Handle);
                // SM_CXMINTRACK, winuser.h. The control: the question does arise.
                var least = GetSystemMetricsForDpi(34, dpi);
                Assert.InRange(sign.Edges.Width, 1, least - 1);
                Assert.True(_window.IsMirroring);
                sign.End();
            }
            finally
            {
                _ = SetThreadDpiAwarenessContext(before);
            }
        }
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SetThreadDpiAwarenessContext(nint awareness);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSystemMetricsForDpi(int index, uint dpi);

    // For this thread only, and nothing is sent to Windows' input.
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SetMessageExtraInfo(nint mark);

    /// <summary>The next look finds each fault, whatever the sign is doing.</summary>
    private void IsMissedInEachForm(TestClient client)
    {
        foreach (var form in new[] { "open", "small", "dragged", "gliding" })
        {
            foreach (var isMovedAway in new[] { false, true })
            {
                AgreeAgain(client);
                var sign = new SignInTest(this);
                if (form == "small")
                    Pass(client, 5_000, sign);
                Assert.Equal(form != "small", sign.Window.IsOpen);
                if (form is "dragged" or "gliding")
                {
                    var (x, y) = (sign.Edges.Left + 20, sign.Edges.Top + 10);
                    Assert.True(sign.Window.Press((x, y), isMouse: true));
                    sign.Window.Drag((x, y + 300), isMouse: true);
                    if (form == "gliding")
                        sign.Window.LetGo();
                }

                Pass(client, 10, sign);
                Assert.True(_window.IsMirroring, form);

                if (isMovedAway)
                    _ = MoveAway(sign.Handle);
                else
                    sign.IsShown = false;
                sign.Window.Tick();

                Assert.False(_window.IsMirroring, form);
                Assert.Contains(isMovedAway ? "wasn't on the main monitor" : "was hidden", _window.Notice, StringComparison.Ordinal);
                sign.End();
            }
        }
    }

    private void DrawsTheSign(TestClient client)
    {
        AgreeAgain(client);
        Draws("sign-open", Sees);
        Draws("sign-small", Sees, isOpen: false);
        _ = new PageRenderer(Tabs(), 1280, 300).Render("sign-over-tabs");

        // The clock jumped for the small one, which cost the connection. The words come from what really happens, so
        // they stay whoever asks the server again while a picture is drawn.
        client = MirrorsAnew();
        AgreeAgain(client);
        Pass(client, 600_000);
        Draws("sign-paused", Paused);
        for (var i = 0; i < 4; i++)
        {
            _world.NowMicros += 1_000 * World.Ms;
            _server.SignSeen();
            _server.Tick();
        }

        _window.Refresh();
        Draws("sign-longest", LostPaused);

        void Draws(string name, string words, bool isOpen = true)
        {
            Assert.Equal((true, words), (_window.IsMirroring, _window.MirrorSignText));
            // In every look, and in little room with the largest text.
            var texts = DrawEverywhere(name, (width, height) => new PageRenderer(Card(isOpen), width, height), hasHeadline: false);
            Assert.Equal(isOpen ? ["Stop (Ctrl+Alt+P)", words] : ["Stop"], texts);
            foreach (var theme in new[] { "dark", "light" })
            {
                Dress(theme);
                _ = new PageRenderer(Card(isOpen), 640, 60).Render($"{name}-{theme}");
            }
        }
    }

    /// <summary>What the sign shows now, without its window.</summary>
    private FrameworkElement Card(bool isOpen)
    {
        var sign = new MirrorSign(_window) { IsPointedAt = () => false };
        if (!isOpen)
            _world.NowMicros += 6_000 * World.Ms;
        sign.Tick();
        Assert.Equal(isOpen, sign.IsOpen);
        var card = (FrameworkElement)sign.Content;
        sign.Content = null;
        (card.HorizontalAlignment, card.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        return card;
    }

    /// <summary>Something like the top of a browser, twice, to see how much of its tabs the sign covers.</summary>
    private StackPanel Tabs()
    {
        var both = new StackPanel();
        foreach (var isOpen in new[] { true, false })
        {
            var strip = new Canvas { Height = 150, Background = Paint("#DEE1E6") };
            for (var i = 0; i < 7; i++)
            {
                var name = new TextBlock { Text = $"Browser tab {i + 1}", FontSize = 12, Foreground = Paint("#3C4043") };
                name.Margin = new Thickness(12, 9, 0, 0);
                var tab = new Border { Width = 168, Height = 34, CornerRadius = new CornerRadius(8, 8, 0, 0), Child = name };
                tab.Background = Paint(i == 1 ? "#FFFFFF" : "#CDD1D8");
                strip.Children.Add(At(8 + (i * 172), 6, tab));
            }

            strip.Children.Add(At(0, 40, new Border { Width = 1280, Height = 40, Background = Paint("#FFFFFF") }));
            strip.Children.Add(At(120, 46, new Border { Width = 1000, Height = 28, CornerRadius = new CornerRadius(14), Background = Paint("#F1F3F4") }));
            var card = Card(isOpen);
            // The small one stands at the right end of the open one, as SignPlace says.
            card.Measure(new Size(1280, 150));
            var open = Card(isOpen: true);
            open.Measure(new Size(1280, 150));
            strip.Children.Add(At(((1280 + open.DesiredSize.Width) / 2) - card.DesiredSize.Width, 0, card));
            both.Children.Add(strip);
        }

        return both;

        static SolidColorBrush Paint(string colour) => new((Color)ColorConverter.ConvertFromString(colour));

        static UIElement At(double left, double top, UIElement part)
        {
            Canvas.SetLeft(part, left);
            Canvas.SetTop(part, top);
            return part;
        }
    }

    private TestClient MirrorsAnew()
    {
        _server.EnableMirroring<ScreenPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach, signSaysSeen: null);
        _window.SetPauseShortcut(works: true);
        _window.Captures.Apply = _ => true;
        _server.Disconnect(ByeReason.None);
        for (var i = 0; i < 20; i++)
            _server.Tick();
        var client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        _window.Refresh();
        return client;
    }

    private void AgreeAgain(TestClient client)
    {
        _world.LastInputUs = null;
        _window.StopMirroring();
        Pass(client, 2_000);
        _window.AskToMirror();
        Pass(client, 2_000);
        client.Received.Clear();
        _window.AnswerMirroring(show: true);
        _window.SignLooked(SignFault.None);
        Assert.True(_server.IsMirroring);
        Assert.Null(_window.Notice);

        // The iPad takes the offer, which lasts for 10 s only.
        var offer = client.Messages().OfType<Message.MirrorOffer>().Single();
        using var channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        var mirroring = _server.CurrentMirroring!;
        Shows(0);
        // And one picture. Before that, a lost connection ends it at once.
        Assert.True(mirroring.TrySeal(World.Picture(), new byte[64], _world.NowMicros, out _));
        Shows(1);

        void Shows(uint count)
        {
            Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
            var packet = new byte[2_000];
            Assert.True(channel.TrySeal(
                shown[..Codec.Encode(new Message.PictureShown(count, count), shown)], packet, out var length));
            Assert.True(mirroring.TryReceive(packet.AsSpan(0, length), this));
        }
    }

    /// <summary>Time goes by, and the sign, if there is one, looks ten times a second.</summary>
    private void Pass(TestClient client, long ms, SignInTest? sign = null)
    {
        for (var left = ms; left > 0; left -= 100)
        {
            _world.NowMicros += Math.Min(left, 100) * World.Ms;
            var now = (ulong)_world.NowMicros;
            client.Send(_server, seq => new Message.Pong(seq, now, now, now));
            if (sign is null)
                _server.SignSeen();
            else
                sign.Window.Tick();
            _server.Tick();
        }

        _window.Refresh();
    }

    // Other words for a moment. The next look puts the real ones back, so nothing may run on the dispatcher before the
    // test has seen what it wanted.
    private void Say(string words) =>
        typeof(WindowModel).GetProperty(nameof(WindowModel.MirrorSignText))!.SetValue(_window, words);

    /// <summary>A sign whose window exists but is never shown, so only that much of Windows' answer is made up.</summary>
    private sealed class SignInTest
    {
        private readonly World _clock;

        public SignInTest(WindowModelTests test, SignFile? file = null)
        {
            _clock = test._world;
            Window = new MirrorSign(test._window, window => SignWindow.Read(window) with { IsVisible = IsShown }, file)
            {
                IsPointedAt = () => IsPointedAt,
            };
            Handle = new WindowInteropHelper(Window).EnsureHandle();
            First = Edges;
            HwndSource.FromHwnd(Handle).AddHook((nint _, int message, nint _, nint _, ref bool _) =>
            {
                // WM_WINDOWPOSCHANGED, winuser.h.
                if (message == 0x0047)
                    Moves.Add(Edges);
                return 0;
            });
            Call("OnContentRendered", EventArgs.Empty);
        }

        public MirrorSign Window { get; }

        public nint Handle { get; }

        public bool IsShown { get; set; } = true;

        public bool IsPointedAt { get; set; }

        /// <summary>Where it was before it was ever drawn.</summary>
        public PenRegion First { get; }

        /// <summary>Everywhere it has been.</summary>
        public List<PenRegion> Moves { get; } = [];

        public PenRegion Edges => SignWindow.EdgesOf(Handle)!.Value;

        public Button Stop => (Button)Window.FindName("Stop");

        public Image Mark => (Image)Window.FindName("Mark");

        /// <summary>Where it was told to be, and how large.</summary>
        public PenRegion? Asked => (PenRegion?)typeof(MirrorSign)
            .GetField("_asked", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Window);

        /// <summary>A press of the left button beside "Stop", for which Windows says this. The sign gets the mouse.</summary>
        public void PressWith(nint mark)
        {
            Window.TakeMouse = () => true;
            var before = SetMessageExtraInfo(mark);
            ((UIElement)Window.Content).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
            });
            _ = SetMessageExtraInfo(before);
        }

        /// <summary>Where it is once it has reached the edge.</summary>
        public PenRegion Settled()
        {
            _clock.NowMicros += 300 * World.Ms;
            Window.Tick();
            return Edges;
        }

        public void End()
        {
            Call("Leave");
            Drain();
        }

        private void Call(string name, params object[] arguments) =>
            typeof(MirrorSign).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, arguments);
    }
}
