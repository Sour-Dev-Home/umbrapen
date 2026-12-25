using System.Globalization;
using System.Text;

namespace Umbrapen.Session.Pairing;

/// <summary>Makes a device's own name safe to show (threat 18).</summary>
internal static class DeviceNameText
{
    public const string Unnamed = "(no name)";

    // Real writing stacks two or three on a letter. Dozens reach over the texts above and below the name.
    private const int MaxMarksInARow = 4;

    // As long as a name can be on the wire (spec-v0, DeviceName).
    private const int MaxBytes = 64;

    /// <summary>
    /// Without control, direction and other invisible characters, on one line, in Unicode's Form C, and no longer than
    /// a name on the wire. Names that look the same come out the same, so that the window can number them. Not covered:
    /// letters that look alike, such as "l" and "I", or the Latin and the Cyrillic "a" (threat 18).
    /// </summary>
    public static string Clean(string name)
    {
        var text = new StringBuilder(name.Length);
        var showsSomething = false;
        var marks = 0;
        var bytes = 0;
        foreach (var rune in Composed(name).EnumerateRunes())
        {
            marks = IsMark(Rune.GetUnicodeCategory(rune)) ? marks + 1 : 0;
            // Many spaces would push what follows the name out of sight.
            var isSpace = Rune.IsWhiteSpace(rune);
            if (marks > MaxMarksInARow || (isSpace && (text.Length == 0 || text[^1] == ' ')))
                continue;
            var next = isSpace ? new Rune(' ') : rune;
            // Form C makes a few characters longer.
            bytes += next.Utf8SequenceLength;
            if (bytes > MaxBytes)
                break;
            text.Append(next);
            showsSomething |= !isSpace && !IsMark(Rune.GetUnicodeCategory(rune));
        }

        return showsSomething ? text.ToString().Trim() : Unnamed;
    }

    // What can be seen, with "é" in one form however it was typed. Rune by rune first: half of a surrogate pair comes
    // out as U+FFFD, and Normalize would throw on it.
    private static string Composed(string name)
    {
        var visible = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            if (IsVisible(Rune.GetUnicodeCategory(rune)) && !LooksBlank(rune.Value) && !IsUnseenMark(rune.Value))
                visible.Append(rune);
        }

        return visible.ToString().Normalize(NormalizationForm.FormC);
    }

    // Marks that draw nothing: the grapheme joiner, two Khmer vowels and the variation selectors. They are Unicode's
    // default-ignorable marks [NEEDS VERIFICATION against DerivedCoreProperties.txt].
    private static bool IsUnseenMark(int codePoint) =>
        codePoint is 0x034F or 0x17B4 or 0x17B5 or (>= 0x180B and <= 0x180F) or (>= 0xFE00 and <= 0xFE0F)
            or (>= 0xE0100 and <= 0xE01EF);

    // Letters and symbols that fonts draw as empty space: Hangul fillers, the empty Braille pattern, blank hieroglyphs
    // and an empty note head.
    private static bool LooksBlank(int codePoint) =>
        codePoint is 0x115F or 0x1160 or 0x2800 or 0x3164 or 0xFFA0 or 0x13441 or 0x13442 or 0x1D159;

    // Accents and the like change the character before them, and show nothing alone.
    private static bool IsMark(UnicodeCategory category) => category is
        UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    // Format holds the direction marks. Private use and unassigned characters can look like anything.
    private static bool IsVisible(UnicodeCategory category) => category is not (
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
        or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
        or UnicodeCategory.Surrogate);
}
