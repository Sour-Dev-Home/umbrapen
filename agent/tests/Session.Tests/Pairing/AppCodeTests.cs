using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Tests.Pairing;

/// <summary>The code for the iPad's app, with docs/protocol/vectors/pairing-codes.json.</summary>
public class AppCodeTests
{
    private const int Port = 47810;

    private static readonly IPAddress Home = IPAddress.Parse("192.168.1.20");

    [Fact]
    public void Every_valid_release_code_of_the_vectors_is_written()
    {
        var codes = ValidCodes("release");

        Assert.Equal(3, codes.Count);
        foreach (var (text, address, port, secret) in codes)
            Assert.Equal(text, TextOf(address, port, secret));
    }

    [Fact]
    public void A_development_code_is_never_written()
    {
        var codes = ValidCodes("web address");

        Assert.Equal(2, codes.Count);
        foreach (var (_, address, port, secret) in codes)
            Assert.Matches("^UMBRAPEN [A-Za-z0-9_-]{74}$", TextOf(address, port, secret));
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(65536)]
    [InlineData(65536 + Port)]
    public void A_port_that_no_app_can_reach_is_refused(int port) => AssertRefused(Home, port, Secret());

    [Theory]
    [InlineData("fe80::1")]
    [InlineData("::1")]
    [InlineData("::")]
    [InlineData("::ffff:192.168.1.20")]
    public void An_IPv6_address_is_refused_also_one_that_holds_an_IPv4_address(string address) =>
        AssertRefused(IPAddress.Parse(address), Port, Secret());

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("0.255.255.255")]
    [InlineData("224.0.0.0")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    public void An_address_that_the_app_refuses_is_refused(string address) =>
        AssertRefused(IPAddress.Parse(address), Port, Secret());

    [Theory]
    [InlineData(0, 32)]
    [InlineData(15, 32)]
    [InlineData(17, 32)]
    [InlineData(16, 0)]
    [InlineData(16, 31)]
    [InlineData(16, 33)]
    [InlineData(17, 31)]
    public void A_key_id_or_a_secret_of_another_length_is_refused(int keyIdBytes, int secretBytes) =>
        AssertRefused(Home, Port, new QrSecret(new byte[keyIdBytes], new byte[secretBytes]));

    [Fact]
    public void The_text_is_erased_once_it_is_drawn()
    {
        byte[] kept = [];

        var before = AppCode.Draw(Home, Port, Secret(), text =>
        {
            kept = text;
            return text.ToArray();
        });

        Assert.Equal(83, before.Length);
        Assert.DoesNotContain((byte)0, before);
        Assert.Equal(new byte[83], kept);
    }

    [Fact]
    public void The_text_is_erased_when_drawing_fails()
    {
        byte[] kept = [];

        Assert.Throws<InvalidOperationException>(() => AppCode.Draw<string>(Home, Port, Secret(), text =>
        {
            kept = text;
            throw new InvalidOperationException();
        }));

        Assert.Equal(new byte[83], kept);
    }

    private static void AssertRefused(IPAddress address, int port, QrSecret secret)
    {
        var isDrawn = false;

        var thrown = Record.Exception(() => AppCode.Draw(address, port, secret, _ => isDrawn = true));

        Assert.IsAssignableFrom<ArgumentException>(thrown);
        Assert.False(isDrawn);
    }

    private static QrSecret Secret() =>
        new([.. Enumerable.Range(1, 16).Select(i => (byte)i)], [.. Enumerable.Range(200, 32).Select(i => (byte)i)]);

    private static string TextOf(IPAddress address, int port, QrSecret secret) =>
        AppCode.Draw(address, port, secret, Encoding.ASCII.GetString);

    private static List<(string Text, IPAddress Address, int Port, QrSecret Secret)> ValidCodes(string kind)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "vectors", "pairing-codes.json");
        return
        [
            .. from vector in JsonNode.Parse(File.ReadAllText(file))!.AsArray()
               let code = vector!["code"]
               where code is not null && ((string)vector["name"]!).StartsWith(kind, StringComparison.Ordinal)
               select (
                   (string)vector["text"]!,
                   IPAddress.Parse((string)code["address"]!),
                   (int)code["port"]!,
                   new QrSecret(
                       Convert.FromHexString((string)code["key_id"]!), Convert.FromHexString((string)code["key"]!)))
        ];
    }
}
