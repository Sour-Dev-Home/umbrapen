using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Umbrapen.App.Tests.Capture;

/// <summary>
/// Finds a known picture, or any 8 bytes in a row of it, in a file or a text. The picture has to be noise, so that nothing
/// else looks like a part of it.
/// <para>
/// Found: the bytes as they are, also in the middle of something else, and written as hexadecimal numbers, decimal numbers or
/// base64, and pixels written as one decimal number each. Not found: pixels as decimal numbers without their A or with two in
/// one number, pixels whose fourth byte isn't FF, as Windows may give them, where that byte is written too, hexadecimal
/// numbers without their leading zeros, bytes escaped as in <c>\x1F</c> or <c>%1F</c>, what was compressed again, encrypted or
/// drawn anew, and fewer than 8 bytes, which are two pixels.
/// </para>
/// </summary>
internal sealed partial class PictureTraces
{
    private const int PartBytes = sizeof(ulong);

    // Fewer different ones are a run of one colour or filling bytes, which other files have too.
    private const int LeastDifferent = 5;

    // Pictures are made on another thread than the one that searches.
    private readonly Lock _turn = new();
    private readonly HashSet<ulong> _parts = [];

    /// <summary>Pixels as 0xAARRGGBB. They are found in memory's order and as the numbers read, with and without the A.</summary>
    public void AddPixels(ReadOnlySpan<uint> pixels)
    {
        var (four, three) = (new byte[pixels.Length * 4], new byte[pixels.Length * 3]);
        var (fourRead, threeRead) = (new byte[four.Length], new byte[three.Length]);
        for (var i = 0; i < pixels.Length; i++)
        {
            var (a, r, g, b) = (
                (byte)(pixels[i] >> 24), (byte)(pixels[i] >> 16), (byte)(pixels[i] >> 8), (byte)pixels[i]);
            ((byte[])[b, g, r, a]).CopyTo(four, i * 4);
            ((byte[])[a, r, g, b]).CopyTo(fourRead, i * 4);
            ((byte[])[b, g, r]).CopyTo(three, i * 3);
            ((byte[])[r, g, b]).CopyTo(threeRead, i * 3);
        }

        foreach (var bytes in (byte[][])[four, three, fourRead, threeRead])
            Add(bytes);
    }

    /// <summary>A whole JPEG. What stands before the picture itself, such as its tables, is the same in others.</summary>
    public void AddJpeg(ReadOnlySpan<byte> jpeg)
    {
        var start = jpeg.IndexOf((ReadOnlySpan<byte>)[0xFF, 0xDA]);
        Assert.True(start > 0, "No JPEG");
        Add(jpeg[start..]);
    }

    public bool IsIn(ReadOnlySpan<byte> bytes) =>
        HasPart(bytes)
        // Every byte is a character here, and what was written with two bytes for each has zeros in between.
        || IsWrittenIn(Encoding.Latin1.GetString(bytes).Replace("\0", "", StringComparison.Ordinal));

    public bool IsIn(string text) => IsIn(Encoding.Unicode.GetBytes(text)) || IsIn(Encoding.Latin1.GetBytes(text));

    private bool IsWrittenIn(string text)
    {
        foreach (Match run in Hexadecimal().Matches(text))
        {
            var digits = NotADigit().Replace(run.Value, "");
            // The first digit may belong to something before it.
            for (var skipped = 0; skipped < 2; skipped++)
            {
                if (HasPart(Convert.FromHexString(digits.AsSpan(skipped, (digits.Length - skipped) / 2 * 2))))
                    return true;
            }
        }

        foreach (Match run in Decimal().Matches(text))
        {
            var numbers = NotANumber().Split(run.Value).Where(number => number.Length > 0)
                .Select(number => int.Parse(number, CultureInfo.InvariantCulture));
            if (HasPart([.. numbers.Select(number => (byte)number)]))
                return true;
        }

        foreach (Match run in Whole().Matches(text))
        {
            var pixels = NotSigned().Split(run.Value)
                .Select(number => long.TryParse(number, CultureInfo.InvariantCulture, out var pixel) ? pixel : 0)
                .Select(pixel => unchecked((uint)pixel)).ToArray();
            if (HasPart(MemoryMarshal.AsBytes(pixels.AsSpan())))
                return true;
        }

        // As JSON writes a plus sign, and as addresses write both signs.
        var plain = text.Replace("\\u002B", "+", StringComparison.OrdinalIgnoreCase).Replace('-', '+').Replace('_', '/');
        foreach (Match run in Base64().Matches(plain))
        {
            for (var skipped = 0; skipped < 4; skipped++)
            {
                if (HasPart(Convert.FromBase64String(run.Value.Substring(skipped, (run.Length - skipped) / 4 * 4))))
                    return true;
            }
        }

        return false;
    }

    private void Add(ReadOnlySpan<byte> bytes)
    {
        lock (_turn)
        {
            for (var at = 0; at + PartBytes <= bytes.Length; at++)
            {
                var part = bytes.Slice(at, PartBytes);
                if (DifferentIn(part) >= LeastDifferent)
                    _parts.Add(MemoryMarshal.Read<ulong>(part));
            }
        }
    }

    private bool HasPart(ReadOnlySpan<byte> bytes)
    {
        lock (_turn)
        {
            for (var at = 0; at + PartBytes <= bytes.Length; at++)
            {
                if (_parts.Contains(MemoryMarshal.Read<ulong>(bytes[at..])))
                    return true;
            }
        }

        return false;
    }

    private static int DifferentIn(ReadOnlySpan<byte> part)
    {
        var different = 0;
        for (var i = 0; i < part.Length; i++)
        {
            if (!part[..i].Contains(part[i]))
                different++;
        }

        return different;
    }

    // Eight bytes or more, with what people put between them.
    [GeneratedRegex(@"(?:(?:0x)?[0-9A-Fa-f]{2}[\s,:;-]*){8,}")]
    private static partial Regex Hexadecimal();

    [GeneratedRegex(@"0x|[^0-9A-Fa-f]")]
    private static partial Regex NotADigit();

    [GeneratedRegex(@"(?:\d{1,3}[\s,;]+){7,}\d{1,3}")]
    private static partial Regex Decimal();

    // Two pixels or more, each one number of 32 bits. With the A they have nine or ten digits, or fewer with a minus.
    [GeneratedRegex(@"-?\d{1,10}(?:[\s,;]+-?\d{1,10})+")]
    private static partial Regex Whole();

    [GeneratedRegex(@"[^\d-]+")]
    private static partial Regex NotSigned();

    [GeneratedRegex(@"\D+")]
    private static partial Regex NotANumber();

    [GeneratedRegex("[A-Za-z0-9+/]{12,}")]
    private static partial Regex Base64();
}
