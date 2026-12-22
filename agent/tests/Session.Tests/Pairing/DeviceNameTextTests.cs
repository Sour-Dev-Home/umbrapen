using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Tests.Pairing;

public class DeviceNameTextTests
{
    [Theory]
    [InlineData("Ana's iPad", "Ana's iPad")]
    [InlineData("Zoë 平板 🖊", "Zoë 平板 🖊")]
    [InlineData("  iPad  ", "iPad")]
    [InlineData("Paused    \u3000\u00A0  iPad", "Paused iPad")] // Spaces that would push the rest out of sight.
    [InlineData("iPad\r\nAllowed\t!", "iPadAllowed!")]
    [InlineData("a\u202Eb\u2066c\u200Fd", "abcd")] // Direction.
    [InlineData("a\u200Bb\uFEFFc\u2028d\u2029e", "abcde")] // Invisible, and line breaks.
    [InlineData("a\uE000b", "ab")] // Private use: any picture at all.
    [InlineData("\u202E\u0007 ", DeviceNameText.Unnamed)]
    [InlineData("\u3164\u2800\u115F\u1160\uFFA0", DeviceNameText.Unnamed)] // Letters and symbols that look blank.
    [InlineData("\U0001D159\U00013441\U00013442", DeviceNameText.Unnamed)] // An empty note head, and blank hieroglyphs.
    [InlineData("\u034F\u0301\uFE0F", DeviceNameText.Unnamed)] // Marks with nothing to sit on.
    public void Only_visible_text_remains(string name, string shown) =>
        Assert.Equal(shown, DeviceNameText.Clean(name));
}
