using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Umbrapen.Core.Pen;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>One tap of the pen on the sign's "Stop", through WPF's own handling of the pointer. Nothing is shown.</summary>
public sealed partial class WindowModelTests
{
    private void OneTapOfThePenStops(TestClient client)
    {
        var file = new SignFile(Path.Combine(_folder, "sign-pen.json"), run: work => work());
        var missed = new List<string>();
        foreach (var place in new SignPlace[] { new(false, 0), new(false, 1), new(true, 0), new(true, 1) })
        {
            foreach (var isOpen in new[] { true, false })
            {
                file.Keep(place);
                AgreeAgain(client);
                var sign = new SignInTest(this, file);
                using var pointer = new PointerInTest(sign);
                if (!isOpen)
                    Pass(client, 5_000, sign);
                Assert.Equal(isOpen, sign.Window.IsOpen);

                _world.LastInputUs = _world.NowMicros;
                pointer.Tap(PointerInTest.MiddleOf(sign.Stop));
                if (_window.IsMirroring)
                    missed.Add($"{place} {(isOpen ? "open" : "small")}");
                sign.End();
            }
        }

        Assert.Equal("", string.Join("; ", missed));
        ThePenKeepsTheFormAndTheMouseOpens(client);
    }

    private void ThePenKeepsTheFormAndTheMouseOpens(TestClient client)
    {
        AgreeAgain(client);
        var sign = new SignInTest(this);
        using var pointer = new PointerInTest(sign);

        // The words' time runs out under the pen: the size stays until the pen has gone.
        Pass(client, 4_900, sign);
        _world.LastInputUs = _world.NowMicros;
        pointer.Hover(PointerInTest.MiddleOf(sign.Mark));
        Pass(client, 500, sign);
        Assert.True(sign.Window.IsOpen);
        pointer.Hover((-5_000, -5_000));
        Pass(client, 1_000, sign);
        Assert.False(sign.Window.IsOpen);

        // The small one stays small under the pen, also at the next looks. A tap beside "Stop" does nothing.
        _world.LastInputUs = _world.NowMicros;
        var small = sign.Edges;
        pointer.Tap(PointerInTest.MiddleOf(sign.Mark));
        Assert.Equal((true, small, false), (_window.IsMirroring, sign.Edges, sign.Window.IsHeld));
        var stop = PointerInTest.MiddleOf(sign.Stop);
        pointer.Hover(stop);
        Pass(client, 500, sign);
        Assert.False(sign.Window.IsOpen);

        // The control: the mouse opens it at once.
        pointer.Hover((-5_000, -5_000));
        _world.LastInputUs = null;
        pointer.Hover(stop);
        Assert.True(sign.Window.IsOpen);
        sign.End();
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKeyboardState(Span<byte> keys);

    // For this thread only, and nothing is sent to Windows' input.
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState(ReadOnlySpan<byte> keys);

    /// <summary>
    /// Gives WPF the reports that it makes itself out of a pen, in the same order. A window that was never shown has no
    /// visible content, so the sign's content stands in another hidden window here, always at the sign's place and in its
    /// size.
    /// </summary>
    private sealed class PointerInTest : IDisposable
    {
        private const int Popup = unchecked((int)0x8000_0000); // WS_POPUP, winuser.h: without WS_VISIBLE
        private const int LeftButton = 0x01; // VK_LBUTTON, winuser.h
        private const BindingFlags Hidden =
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        private static readonly Assembly Core = typeof(Mouse).Assembly;
        private readonly HwndSource _host;

        public PointerInTest(SignInTest sign)
        {
            var card = (FrameworkElement)sign.Window.Content;
            sign.Window.Content = null;
            var at = sign.Edges;
            _host = new HwndSource(new HwndSourceParameters("sign", at.Width, at.Height)
            {
                WindowStyle = Popup,
                PositionX = at.Left,
                PositionY = at.Top,
            })
            { RootVisual = card };
            sign.Window.IsPointedAt = () => card.IsMouseOver;
            HwndSource.FromHwnd(sign.Handle).AddHook((nint _, int message, nint _, nint _, ref bool _) =>
            {
                // WM_WINDOWPOSCHANGED, winuser.h.
                if (message == 0x0047 && !_host.IsDisposed)
                    Follow(sign.Edges);
                return 0;
            });
            card.UpdateLayout();
            Move((-5_000, -5_000));
        }

        public static (int X, int Y) MiddleOf(FrameworkElement part)
        {
            part.UpdateLayout();
            var at = part.PointToScreen(new Point(part.ActualWidth / 2, part.ActualHeight / 2));
            return ((int)at.X, (int)at.Y);
        }

        /// <summary>The pointer comes here, and WPF looks once more after a change of the layout.</summary>
        public void Hover((int X, int Y) screen)
        {
            Move(screen);
            // MouseDevice.Synchronize: it takes the last position inside the window, wherever the window is by now. Its
            // own turn would ask Windows which window lies there, and Windows finds no hidden one.
            var last = (Point)typeof(MouseDevice).GetProperty("NonRelativePosition", Hidden)!.GetValue(Mouse.PrimaryDevice)!;
            // From beside it, because WPF ignores a move to where the pointer is.
            Report("AbsoluteMove", last with { X = last.X + 1 });
            Report("AbsoluteMove", last);
        }

        /// <summary>
        /// A hover and a tap. WPF reports the press without a place, so it goes to whatever it believes is under the
        /// pointer, and only then the place again and the release (WispStylusDevice.PlayBackCachedDownInputReport and
        /// WispLogic.PreProcessInput, dotnet/wpf v10.0.16).
        /// </summary>
        public void Tap((int X, int Y) screen)
        {
            Hover(screen);
            Span<byte> keys = stackalloc byte[256];
            Assert.True(GetKeyboardState(keys));
            var before = keys[LeftButton];
            try
            {
                keys[LeftButton] = 0x80;
                Assert.True(SetKeyboardState(keys));
                Report("Button1Press", default);
                Move(screen);
            }
            finally
            {
                keys[LeftButton] = before;
                Assert.True(SetKeyboardState(keys));
            }

            Report("Button1Release", default);
        }

        public void Dispose() => _host.Dispose();

        private void Follow(PenRegion at) =>
            // SWP_NOZORDER and SWP_NOACTIVATE, winuser.h.
            Assert.True(SetWindowPos(_host.Handle, 0, at.Left, at.Top, at.Width, at.Height, 0x0004 | 0x0010));

        private void Move((int X, int Y) screen)
        {
            var at = SignWindow.EdgesOf(_host.Handle)!.Value;
            Report("AbsoluteMove", new Point(screen.X - at.Left, screen.Y - at.Top));
        }

        private void Report(string action, Point client)
        {
            // As WPF does for a window that the pointer wasn't on before.
            var isActive = typeof(MouseDevice).GetProperty("CriticalActiveSource", Hidden)!.GetValue(Mouse.PrimaryDevice) == _host;
            var actions = Enum.Parse(Core.GetType("System.Windows.Input.RawMouseActions")!, isActive ? action : $"Activate, {action}");
            var report = New("RawMouseInputReport", InputMode.Foreground, Environment.TickCount, _host, actions, (int)client.X, (int)client.Y, 0, (nint)0);
            var input = (InputEventArgs)New("InputReportEventArgs", Mouse.PrimaryDevice, report);
            input.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", Hidden)!.GetValue(null)!;
            _ = InputManager.Current.ProcessInput(input);
        }

        private static object New(string type, params object[] arguments) =>
            Activator.CreateInstance(Core.GetType($"System.Windows.Input.{type}")!, Hidden, null, arguments, null)!;
    }
}
