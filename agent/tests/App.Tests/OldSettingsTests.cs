using System.IO;
using Umbrapen.Core.Keys;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>
/// The settings file of a version that had switches on the PC (ADR 0014, "The switches leave the PC"). Nobody could
/// switch anything on again there, so it counts no more, and it stays as it is.
/// </summary>
public sealed class OldSettingsTests : IDisposable
{
    private const string AllOff =
        """
        {"schema":1,"penFeel":"firm","drawingArea":{"left":0,"top":0,"width":1,"height":1},"tapsUndo":false,
        "toolsFromIPad":false,"viewFromIPad":false,"viewByOneFinger":false}
        """;

    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)7, 16)];

    private readonly string _folder = Directory.CreateTempSubdirectory("umbrapen-test-").FullName;
    private readonly World _world = new();
    private readonly Keyboard _keys = new();
    private readonly TestClient _client = new(Id, new byte[32]);

    public void Dispose()
    {
        _client.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData(AllOff)]
    [InlineData("{")]
    public void Taps_tools_and_the_view_work_whatever_an_old_file_says(string old)
    {
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, old);
        using var store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        Assert.True(((IDeviceKeys)store).TryAdd(Id, new byte[32], "iPad"));
        var pen = new PenInput(new NoSink(), new PenRegion(0, 0, 1000, 1000), _world);
        var taps = new TapKeys(_keys, _world);
        using var server = new SessionServer(store, pen, _world, _world, _world, taps: taps);
        using var connection = new Connection(server, store, _world, new TestNetwork().Parts(server), _ => { });
        var window = new WindowModel(
            server, store, _world, connection, new PenGuard(_world, () => server.Status.LastPenInputUs));
        _world.Activate(server, _client);
        _client.Send(server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, 0, 100, 100));
        _client.Messages();

        _client.Send(server, seq => new Message.WantedView(seq, Now, 0.5f, 0.25f, 0.5f));
        _world.NowMicros += World.Ms * 200;
        _client.Send(server, seq => new Message.ButtonEvent(seq, Now, ButtonKind.TwoFingerTap, ButtonPhase.Ended));
        _world.NowMicros += World.Ms * 200;
        _client.Send(server, seq => new Message.ToolEvent(seq, Now, ToolId.Redo, ButtonPhase.Ended));
        window.Refresh();

        Assert.Equal(2, _keys.Sent);
        var shown = Assert.Single(_client.Messages().OfType<Message.ShownView>());
        Assert.Equal(
            (new PixelEdges(500, 250, 1000, 750), ViewFingers.One | ViewFingers.Two), (shown.View, shown.Fingers));
        Assert.Null(window.Notice);
        Assert.Equal(old, File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(_folder, "settings*"));
    }

    private ulong Now => (ulong)_world.NowMicros;

    private sealed class Keyboard : IKeyboard
    {
        public int Sent { get; private set; }

        public bool IsModifierHeld() => false;

        public int Send(ReadOnlySpan<KeyStroke> strokes)
        {
            Sent++;
            return strokes.Length;
        }
    }

    private sealed class NoSink : IPenSink
    {
        public bool Apply(in PenState state) => true;

        public bool Lift() => true;

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        public void Dispose()
        {
        }
    }
}
