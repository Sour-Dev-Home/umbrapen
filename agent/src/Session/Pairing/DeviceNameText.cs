using System.Globalization;
using System.Text;

namespace Umbrapen.Session.Pairing;

/// <summary>Makes a device's own name safe to show (threat 18).</summary>
internal static class DeviceNameText
{
    public const string Unnamed = "(no name)";

    /// <summary>Without control, direction and other invisible characters, on one line.</summary>
    public static string Clean(string name)
    {
        var text = new StringBuilder(name.Length);
        var showsSomething = false;
        foreach (var rune in name.EnumerateRunes())
        {
            if (!IsVisible(Rune.GetUnicodeCategory(rune)) || LooksBlank(rune.Value))
                continue;
            // Many spaces would push what follows the name out of sight.
            if (!Rune.IsWhiteSpace(rune))
                text.Append(rune);
            else if (text.Length > 0 && text[^1] != ' ')
                text.Append(' ');
            showsSomething |= !Rune.IsWhiteSpace(rune) && !IsMark(Rune.GetUnicodeCategory(rune));
        }

        return showsSomething ? text.ToString().Trim() : Unnamed;
    }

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
