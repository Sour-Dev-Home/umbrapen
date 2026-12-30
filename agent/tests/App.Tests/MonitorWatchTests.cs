using System.Diagnostics;
using System.IO;
using Umbrapen.App.Tests.Capture;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>How the program's pen gets to know the monitor. The monitors are made up, and no agent is made.</summary>
public sealed class MonitorWatchTests : IDisposable
{
    private static readonly TimeSpan _long = TimeSpan.FromSeconds(30);

    private readonly string _folder = Directory.CreateTempSubdirectory("umbrapen-tests-").FullName;
    private readonly World _world = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_servers_ticks_follow_what_the_watch_reads()
    {
        var after = new PenRegion(0, 0, 1280, 720);
        using var server = new SessionServer(_world, _world, _world, _world, _world);
        using var watch = new MonitorWatch(
            () => new MonitorPlace("one", after, 0), _world, error => Assert.Fail(error.Message));

        AgentWiring.FollowTheMonitor(server, watch);

        var since = Stopwatch.StartNew();
        while (_world.Monitor != after && since.Elapsed < _long)
        {
            server.Tick();
            Thread.Sleep(10);
        }

        Assert.Equal(after, _world.Monitor);
    }

    /// <summary>The test above says nothing of the program unless that asks for the same, with the real monitor.</summary>
    [Fact]
    public void The_program_lets_its_server_follow_the_real_monitor()
    {
        const string TheProgram = "Umbrapen.App.Agent..ctor";

        Assert.Equal([TheProgram], CodeReader.CallersOf(
            method => method.IsConstructor && method.DeclaringType == typeof(SessionServer), CodeReader.Ours));
        Assert.Equal([TheProgram], CodeReader.CallersOf(
            method => method.DeclaringType == typeof(AgentWiring) && method.Name == nameof(AgentWiring.FollowTheMonitor),
            CodeReader.Ours));
        Assert.Contains(TheProgram, CodeReader.CallersOf(
            method => method.DeclaringType == typeof(MainMonitor) && method.Name == nameof(MainMonitor.Read),
            CodeReader.Ours));
    }

    [Fact]
    public void A_reading_that_hangs_keeps_neither_the_end_nor_the_next_start()
    {
        var path = Path.Combine(_folder, "devices.dat");
        var store = DeviceStore.Open(path, TimeProvider.System);
        using var hangs = new ManualResetEventSlim();
        using var goesOn = new ManualResetEventSlim();
        using var isOver = new ManualResetEventSlim();
        var watch = new MonitorWatch(
            () =>
            {
                hangs.Set();
                goesOn.Wait();
                isOver.Set();
                return null;
            },
            _world, _ => { });
        watch.Start();
        Assert.True(hangs.Wait(_long, TestContext.Current.CancellationToken));
        try
        {
            // A second copy can't start while this one runs.
            Assert.ThrowsAny<IOException>(() => DeviceStore.Open(path, TimeProvider.System));

            Assert.True(Bounded.TryRun(() => AgentWiring.TakeApart(watch.Dispose, store.Dispose), _long / 3));

            Assert.False(isOver.IsSet);
            DeviceStore.Open(path, TimeProvider.System).Dispose();
        }
        finally
        {
            goesOn.Set();
            Assert.True(isOver.Wait(_long, CancellationToken.None));
            store.Dispose();
        }
    }
}
