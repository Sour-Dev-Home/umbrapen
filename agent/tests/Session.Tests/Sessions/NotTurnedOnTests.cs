using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// The server never turns mirroring on by itself (docs/release-listener-plan.md, steps 14 and 15). These run on the DLL of
/// either kind of build. That one place of the program does it, and no other DLL, is for
/// <c>App.Tests/Capture/NobodyCapturesTests.cs</c> and <c>check_release.py</c> to say.
/// </summary>
public sealed class NotTurnedOnTests
{
    private const string TurnsOn = nameof(SessionServer.EnableMirroring);
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    [Fact]
    public void Without_it_there_is_no_question_no_yes_and_no_offer()
    {
        var world = new World();
        Assert.True(world.TryAdd(Id, Key, "iPad"));
        using var server = new SessionServer(world, world, world, world, world);
        using var client = new TestClient(Id, Key);
        world.Activate(server, client);
        client.Send(server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, 0xFFFF, 1024, 768));
        _ = client.Messages();

        for (var i = 0; i < 20; i++)
        {
            world.NowMicros += 100 * World.Ms;
            Assert.Null(server.AskToMirror());
            Assert.False(server.AnswerMirroring(
                new MirrorQuestion(sessionId: 1, world.Reach!.Value, long.MaxValue, stops: 0), show: true));
            client.Send(server, world.PenFrame);
            foreach (var kind in Enum.GetValues<MirrorSignalKind>())
                client.Send(server, seq => new Message.MirrorSignal(seq, (ulong)world.NowMicros, kind));
            server.Tick();
        }

        Assert.DoesNotContain(client.Messages(), message => message is Message.MirrorOffer);
        Assert.Null(server.CurrentMirroring);
        Assert.Null(server.Pictures);
        Assert.False(server.IsMirroring);
    }

    [Fact]
    public void Nothing_in_the_servers_own_DLL_turns_it_on()
    {
        // The controls: a call into another DLL, as World's tests make them, and one into the same.
        Assert.Equal(3, Same<int>());
        var here = CalledGenericMethods(typeof(NotTurnedOnTests).Assembly.Location);
        Assert.Contains(TurnsOn, here);
        Assert.Contains(nameof(Same), here);

        Assert.DoesNotContain(TurnsOn, CalledGenericMethods(typeof(SessionServer).Assembly.Location));
    }

    private static int Same<T>() => typeof(T) == typeof(int) ? 3 : 4;

    /// <summary>
    /// The generic methods that a DLL uses. Each use names its types in a table of its own (ECMA-335, II.22.29,
    /// MethodSpec), so a method that isn't there isn't called, and no delegate is made of it.
    /// </summary>
    private static HashSet<string> CalledGenericMethods(string dll)
    {
        using var file = new PEReader(File.OpenRead(dll));
        var data = file.GetMetadataReader();
        var names = new HashSet<string>();
        for (var row = 1; row <= data.GetTableRowCount(TableIndex.MethodSpec); row++)
        {
            var method = data.GetMethodSpecification(MetadataTokens.MethodSpecificationHandle(row)).Method;
            names.Add(data.GetString(method.Kind == HandleKind.MethodDefinition
                ? data.GetMethodDefinition((MethodDefinitionHandle)method).Name
                : data.GetMemberReference((MemberReferenceHandle)method).Name));
        }

        return names;
    }
}
