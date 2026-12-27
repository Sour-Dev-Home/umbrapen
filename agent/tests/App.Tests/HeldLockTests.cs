using System.IO;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The window while the pen hangs inside the server's lock, on another thread.</summary>
public sealed class HeldLockTests : IDisposable
{
    // Only so that a hang ends: the lock is held until the test lets go, so a slow machine proves the same. GitHub's once
    // took over 10 s.
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)7, 16)];
    private static readonly byte[] OtherId = [.. Enumerable.Repeat((byte)8, 16)];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly World _world = new();
    private readonly BlockingTime _time = new();
    private readonly DeviceStore _store;
    private readonly SessionServer _server;
    private readonly Connection _connection;
    private readonly WindowModel _window;
    private readonly TestClient _client = new(Id, new byte[32]);
    private readonly ManualResetEventSlim _held = new();
    private readonly ManualResetEventSlim _release = new();
    private readonly List<Thread> _threads = [];

    public HeldLockTests()
    {
        _store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), _time);
        Assert.True(((IDeviceKeys)_store).TryAdd(Id, new byte[32], "iPad"));
        Assert.True(((IDeviceKeys)_store).TryAdd(OtherId, new byte[32], "Other"));
        _server = new SessionServer(_store, _world, _world, _world, _world);
        _connection = new Connection(_server, _store, _world, new TestNetwork().Parts(_server), _ => { });
        _window = new WindowModel(
            _server, _store, _world, _connection,
            new PenModel(
                Path.Combine(_folder, "settings.json"), _ => { },
                new PenGuard(_world, () => _server.Status.LastPenInputUs), runSave: save => save()));
        for (var i = 0; i < 20; i++)
            _server.Tick();
    }

    public void Dispose()
    {
        _release.Set();
        _time.Release.Set();
        Assert.All(_threads, thread => Assert.True(thread.Join(Patience)));
        _server.Dispose();
        _connection.Dispose();
        _store.Dispose();
        _client.Dispose();
        _held.Dispose();
        _release.Dispose();
        _time.Release.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_window_goes_on_and_says_that_the_pen_stalled()
    {
        _world.Activate(_server, _client);
        HoldTheLock();
        string? text = null;

        var window = Start(() =>
        {
            _world.NowMicros += 1_100 * World.Ms;
            _window.Refresh();
            _world.NowMicros += 1_100 * World.Ms;
            _window.Refresh();
            text = _window.PenOffText;
        });

        Assert.True(window.Join(Patience));
        Assert.Equal("Connected: iPad", _window.Status);
        Assert.Contains("fallen behind", text, StringComparison.Ordinal);
    }

#if DEBUG
    [Fact]
    public void Pause_ends_the_pictures_before_it_waits_for_the_pen()
    {
        var mirroring = Mirror();
        HoldTheLock();

        var pause = Start(() => _window.SetPaused(true));

        Assert.True(SpinWait.SpinUntil(() => mirroring.IsEnded, Patience));
        _release.Set();
        Assert.True(pause.Join(Patience));
        Assert.True(_window.IsPaused);
    }

    [Fact]
    public void Forgetting_the_iPad_ends_its_pictures_before_it_waits_for_the_disk_or_the_pen()
    {
        var mirroring = Mirror();
        HoldTheLock();
        // A pairing that is being saved keeps the list of iPads busy.
        _time.Blocks = true;
        Start(() => ((IDeviceKeys)_store).TryAdd(new byte[16], new byte[32], "New"));
        Assert.True(_time.Asked.Wait(Patience, TestContext.Current.CancellationToken));

        var remove = Start(() => _window.Remove(_window.Devices[0]));

        Assert.True(SpinWait.SpinUntil(() => mirroring.IsEnded, Patience));
        Assert.Equal(2, _store.Devices.Count);
        _time.Release.Set();
        _release.Set();
        Assert.True(remove.Join(Patience));
        Assert.DoesNotContain(_store.Devices, device => device.KeyId.Span.SequenceEqual(Id));
    }

    [Fact]
    public void Forgetting_another_iPad_leaves_the_pictures_on()
    {
        var mirroring = Mirror();

        _window.Remove(_window.Devices[1]);

        Assert.Single(_store.Devices);
        Assert.False(mirroring.IsEnded);
    }

    private Mirroring Mirror()
    {
        _server.EnableMirroring<MadeUpPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach, signSaysSeen: null);
        _world.Activate(_server, _client);
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        Assert.True(_server.AnswerMirroring(_server.AskToMirror()!, show: true));
        return _server.CurrentMirroring!;
    }

    [Fact]
    public void Add_iPad_ends_the_pictures_before_it_waits_for_the_pen()
    {
        var mirroring = Mirror();
        HoldTheLock();

        var add = Start(_window.AddDevice);

        Assert.True(SpinWait.SpinUntil(() => mirroring.IsEnded, Patience));
        Assert.Null(_window.CodeText);
        _release.Set();
        Assert.True(add.Join(Patience));
        Assert.NotNull(_window.CodeText);
    }
#endif

    private void HoldTheLock()
    {
        _world.OnHandle = message =>
        {
            if (message is not Message.PenFrame)
                return;
            _held.Set();
            // Until the test ends: nothing here waits for it to pass.
            _release.Wait();
        };
        Start(() => _client.Send(_server, _world.PenFrame));
        Assert.True(_held.Wait(Patience, TestContext.Current.CancellationToken));
    }

    private Thread Start(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        _threads.Add(thread);
        thread.Start();
        return thread;
    }

    /// <summary>The store asks for the time while it is being changed, so it can be held there.</summary>
    private sealed class BlockingTime : TimeProvider
    {
        public bool Blocks { get; set; }

        public ManualResetEventSlim Asked { get; } = new();

        public ManualResetEventSlim Release { get; } = new();

        public override DateTimeOffset GetUtcNow()
        {
            if (Blocks)
            {
                Asked.Set();
                Release.Wait();
            }

            return DateTimeOffset.UnixEpoch;
        }
    }
}
