using System.Net;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>Which address the PC states: the one that its listener is bound to (spec-v0 §5, "The PC's address").</summary>
public sealed class OwnAddressSocketTests
{
    // Every loopback address is on this PC, as those of a second adapter or a VPN would be.
    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1")]
    [InlineData("127.0.0.2", "127.0.0.3")]
    [InlineData("127.0.0.3", "127.0.0.2")]
    public async Task The_PC_states_the_address_that_it_listens_on(string listens, string sender)
    {
        using var listening = new Listening(address: IPAddress.Parse(listens));

        var answers = await GreetAsync(listening, IPAddress.Parse(sender));

        Assert.IsType<Message.HelloAck>(answers[^1]);
        var stated = Assert.IsType<Message.OwnAddress>(answers[^2]);
        Assert.Equal(IPAddress.Parse(listens).GetAddressBytes(), stated.Address.ToArray());
        Assert.Single(answers.OfType<Message.OwnAddress>());
    }

    [Fact]
    public async Task On_IPv6_the_PC_states_nothing_and_the_app_is_answered()
    {
        using var listening = new Listening(address: IPAddress.IPv6Loopback);

        var answers = await GreetAsync(listening, from: null);

        Assert.IsType<Message.HelloAck>(answers[^1]);
        Assert.Empty(answers.OfType<Message.OwnAddress>());
    }

    /// <summary>What the agent says to an app, up to its first acknowledgement.</summary>
    private static async Task<List<Message>> GreetAsync(Listening listening, IPAddress? from)
    {
        var socket = await listening.OpenAsync(from);
        var client = listening.NewClient();
        await Listening.ShakeAsync(socket, client);
        await Listening.SendAsync(socket, client.Seal(Hello));
        var answers = new List<Message>();
        while (!answers.OfType<Message.HelloAck>().Any())
        {
            client.Send((await Listening.ReceiveAsync(socket))!);
            answers.AddRange(client.Messages());
        }

        return answers;
    }

    private static Message Hello(uint seq) => new Message.Hello(seq, 0, 0, ClientKind.Native, 0, 1024, 768);
}
