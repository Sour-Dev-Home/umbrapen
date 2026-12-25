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

    // Marks pile up on one letter, above and below it, over the texts around the name. The first joins the "a".
    [Theory]
    [InlineData("\u00E1\u0301\u0301\u0301\u0301", 30)]
    [InlineData("\u00E1\u0301\u0301\u0301", 4)]
    [InlineData("\u00E1", 1)]
    public void A_letter_carries_only_a_few_marks(string shown, int marks) =>
        Assert.Equal(shown + "b\u0301", DeviceNameText.Clean("a" + new string('\u0301', marks) + "b\u0301"));

    // Each pair must come out the same, so that the window numbers the second one.
    [Theory]
    [InlineData("iPad\u034F", "iPad")]
    [InlineData("iP\uFE0Fad\uFE00", "iPad")]
    [InlineData("iPad\u180B\u180F", "iPad")]
    [InlineData("iPad\U000E0100\U000E01EF", "iPad")]
    [InlineData("iPad\u17B4\u17B5", "iPad")]
    [InlineData("Jose\u0301", "Jos\u00E9")]
    [InlineData("Jose\u034F\u0301", "Jos\u00E9")] // What kept the two apart is taken out first.
    public void Names_that_look_the_same_are_the_same(string name, string shown) =>
        Assert.Equal(shown, DeviceNameText.Clean(name));

    // U+0958 is 3 bytes, and Form C writes it as two characters of 3 bytes each.
    [Fact]
    public void A_name_that_grows_in_Form_C_stays_as_short_as_one_on_the_wire()
    {
        var shown = DeviceNameText.Clean(new string('\u0958', 21));

        Assert.Equal(string.Concat(Enumerable.Repeat("\u0915\u093C", 10)) + "\u0915", shown);
        Assert.Equal(shown, DeviceNameText.Clean(shown));
    }

    // Not from the wire, where bad UTF-8 is refused: from a stored file. A guard, so that it can never throw.
    [Fact]
    public void Half_of_a_character_does_not_throw() =>
        Assert.Equal("a\uFFFDb", DeviceNameText.Clean("a\uD800b"));
}
