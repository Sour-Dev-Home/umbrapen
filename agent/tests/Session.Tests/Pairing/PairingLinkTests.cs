#if DEBUG
using System.Buffers.Text;
using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Tests.Pairing;

public class PairingLinkTests
{
    [Fact]
    public void The_fragment_holds_the_version_the_key_id_and_the_secret()
    {
        byte[] keyId = [.. Enumerable.Range(1, 16).Select(i => (byte)i)];
        byte[] secret = [.. Enumerable.Range(200, 32).Select(i => (byte)i)];

        var link = new Uri(PairingLink.Create(new Uri("http://192.168.1.20:8080/"), new QrSecret(keyId, secret)));

        Assert.Equal("http://192.168.1.20:8080/", link.GetLeftPart(UriPartial.Query));
        Assert.Matches("^#[A-Za-z0-9_-]{66}$", link.Fragment);
        Assert.Equal([1, .. keyId, .. secret], Base64Url.DecodeFromChars(link.Fragment.AsSpan(1)));
    }
}
#endif
