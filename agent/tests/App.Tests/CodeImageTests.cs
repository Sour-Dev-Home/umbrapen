using System.Net;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using QRCoder;
using Umbrapen.Session.Pairing;

namespace Umbrapen.App.Tests;

/// <summary>The picture of the pairing code, read back square by square.</summary>
public sealed class CodeImageTests
{
    // The release's code always has 83 characters, which makes a code of version 5 with error correction M: 37 squares a
    // side and 4 white ones around them.
    private const int Side = 37;
    private const int Margin = 4;
    private const int DataBytes = 86;

    private static readonly IPEndPoint Port = new(IPAddress.Parse("192.168.1.20"), 47810);

    private static QrSecret Secret(byte first = 0) => new(
        [.. Enumerable.Range(first + 1, 16).Select(i => (byte)i)], [.. Enumerable.Range(first + 100, 32).Select(i => (byte)i)]);

    // A copy, because the text is erased after it was drawn.
    private static string TextOf(QrSecret secret) =>
        AppCode.Draw(Port.Address, Port.Port, secret, bytes => Encoding.ASCII.GetString(bytes));

    [Fact]
    public void The_releases_picture_reads_as_the_apps_code()
    {
        var image = CodeImage.DrawForTheApp(Port, Secret());

        Assert.True(image.IsFrozen);
        var text = Read(Squares(image));
        Assert.Equal(TextOf(Secret()), text);
        Assert.StartsWith("UMBRAPEN ", text, StringComparison.Ordinal);
        // Nothing that a camera app could open.
        Assert.DoesNotContain(text, one => ":/.@".Contains(one, StringComparison.Ordinal));
        // The control: another secret reads as another text.
        Assert.Equal(TextOf(Secret(first: 1)), Read(Squares(CodeImage.DrawForTheApp(Port, Secret(first: 1)))));
    }

    /// <summary>
    /// Square by square, with the margin and the marks that a camera finds the code by: reading it above skips them.
    /// </summary>
    [Fact]
    public void The_releases_picture_has_every_square_of_the_code()
    {
        // The bytes and not the text, which QRCoder may turn into another code that says the same.
        using var code = QRCodeGenerator.GenerateQrCode(
            Encoding.ASCII.GetBytes(TextOf(Secret())), QRCodeGenerator.ECCLevel.M);

        Assert.Equal(code.ModuleMatrix.Select(row => row.Cast<bool>()), Squares(CodeImage.DrawForTheApp(Port, Secret())));
    }

    [Fact]
    public void Each_kind_of_build_shows_its_own_code()
    {
        var image = CodeImage.Draw(Port, Secret());

        Assert.True(image.IsFrozen);
#if DEBUG
        using var code = QRCodeGenerator.GenerateQrCode(
            PairingLink.Create(new Uri("http://192.168.1.20:47810/"), Secret()), QRCodeGenerator.ECCLevel.M);
        Assert.Equal(code.ModuleMatrix.Select(row => row.Cast<bool>()), Squares(image));
#else
        Assert.Equal(TextOf(Secret()), Read(Squares(image)));
#endif
    }

    /// <summary>It runs on a thread of its own, and the caller hears of an error there.</summary>
    [Fact]
    public void A_code_that_the_app_would_refuse_is_not_drawn() =>
        Assert.Throws<ArgumentException>(() => CodeImage.DrawForTheApp(new IPEndPoint(IPAddress.IPv6Loopback, 1), Secret()));

    [Fact]
    public void Only_a_development_build_can_write_the_web_address()
    {
        var writer = typeof(AppCode).Assembly.GetType("Umbrapen.Session.Pairing.PairingLink", throwOnError: false);
#if DEBUG
        Assert.NotNull(writer);
#else
        Assert.Null(writer);
#endif
    }

    /// <summary>Neither the start of a pairing nor the window has a place for the code's text or its bytes.</summary>
    [Fact]
    public void What_the_window_gets_holds_the_picture_alone()
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Assert.Equal(
            [typeof(ImageSource)],
            typeof(PairingStart.Ready).GetFields(All).Select(field => field.FieldType));
        Assert.DoesNotContain(
            typeof(WindowModel).GetFields(All), field => field.FieldType == typeof(byte[]) || field.FieldType == typeof(QrSecret));
    }

    /// <summary>Row by row, whether the middle of each square is black in the drawing.</summary>
    private static bool[][] Squares(ImageSource image)
    {
        var drawing = Assert.IsType<DrawingGroup>(Assert.IsType<DrawingImage>(image).Drawing);
        var parts = drawing.Children.Cast<GeometryDrawing>().ToList();
        Assert.Equal([Colors.White, Colors.Black], parts.Select(part => ((SolidColorBrush)part.Brush).Color));
        var (side, dark) = ((int)parts[0].Bounds.Width, parts[1].Geometry);
        return [.. Enumerable.Range(0, side).Select(y =>
            Enumerable.Range(0, side).Select(x => dark.FillContains(new Point(x + 0.5, y + 0.5))).ToArray())];
    }

    /// <summary>Reads a code of version 5-M by the rules of ISO/IEC 18004, without QRCoder. It repairs nothing.</summary>
    private static string Read(bool[][] squares)
    {
        Assert.Equal(Side + (2 * Margin), squares.Length);
        bool Dark(int x, int y) => squares[y + Margin][x + Margin];

        // What it says of itself, in row 8 and hidden behind a fixed pattern: 00 for M, then the mask.
        Assert.Equal((true, false), (Dark(0, 8), Dark(1, 8)));
        var mask = (Dark(2, 8) ? 0 : 4) + (Dark(3, 8) ? 2 : 0) + (Dark(4, 8) ? 0 : 1);

        var bits = new List<bool>();
        var isUp = true;
        for (var right = Side - 1; right > 0; right -= 2, isUp = !isUp)
        {
            // The column with the small rhythm marks.
            if (right == 6)
                right--;
            for (var step = 0; step < Side; step++)
            {
                var y = isUp ? Side - 1 - step : step;
                foreach (var x in new[] { right, right - 1 })
                {
                    if (!IsMark(x, y))
                        bits.Add(Dark(x, y) ^ IsTurned(mask, x, y));
                }
            }
        }

        var read = bits.Chunk(8).Take(DataBytes).Select(ToNumber).ToArray();
        // Two halves, dealt out in turns.
        var data = read.Where((_, i) => i % 2 == 0).Concat(read.Where((_, i) => i % 2 == 1))
            .SelectMany(one => Enumerable.Range(0, 8).Select(bit => (one >> (7 - bit) & 1) == 1)).ToList();
        // 4 says that bytes follow. Then how many.
        Assert.Equal(4, ToNumber(data[..4]));
        var count = ToNumber(data[4..12]);
        return Encoding.ASCII.GetString([.. data[12..].Chunk(8).Take(count).Select(one => (byte)ToNumber(one))]);
    }

    private static int ToNumber(IEnumerable<bool> bits) => bits.Aggregate(0, (number, bit) => (number << 1) + (bit ? 1 : 0));

    /// <summary>Squares that carry no data: the three corners with what stands beside them, the rhythm and the small mark.</summary>
    private static bool IsMark(int x, int y) =>
        (x <= 8 && y <= 8) || (x >= Side - 8 && y <= 8) || (x <= 8 && y >= Side - 8)
        || x == 6 || y == 6 || (x is >= 28 and <= 32 && y is >= 28 and <= 32);

    private static bool IsTurned(int mask, int x, int y) => mask switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => ((y / 2) + (x / 3)) % 2 == 0,
        5 => (x * y % 2) + (x * y % 3) == 0,
        6 => ((x * y % 2) + (x * y % 3)) % 2 == 0,
        _ => (((x + y) % 2) + (x * y % 3)) % 2 == 0,
    };
}
