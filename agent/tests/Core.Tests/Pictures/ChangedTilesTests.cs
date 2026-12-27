#if DEBUG
using System.Diagnostics;
using System.Runtime.InteropServices;
using Umbrapen.Core.Pictures;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Core.Tests.Pictures;

/// <summary>How much of a picture is new in tiles, counted while it is written over the one before.</summary>
public sealed class ChangedTilesTests(ITestOutputHelper output)
{
    private const int Side = 64;

    public static TheoryData<int> Seeds => LongRun.Seeds(usually: 5);

    [Fact]
    public void A_changed_pixel_is_a_tile_of_each_size_and_a_picture_like_the_last_one_is_none()
    {
        // 4 by 2 tiles of 64, and 2 by 1 of 128.
        var made = new Made(256, 128);
        made.Set(70, 10);
        made.Set(71, 63);

        Assert.True(made.Write(out var tiles));

        Assert.Equal(new PictureTiles(1 / 8.0, 1 / 2.0, 1, 1 / 8.0), tiles);
        Assert.False(made.Write(out tiles));
        Assert.Equal(default, tiles);
    }

    [Theory]
    [InlineData("####|####|####", 1)] // All of it.
    [InlineData("##..|##..|....", 1)]
    [InlineData("#...|.#..|..#.", 3)] // Corners that touch aren't neighbours.
    [InlineData("##..|.##.|....", 2)]
    [InlineData("#..#|#..#|#..#", 2)]
    [InlineData("###.|#...|#...", 2)]
    public void Neighbours_are_joined_to_rectangles_that_hold_nothing_else(string map, int pieces)
    {
        var rows = map.Split('|');
        var made = new Made(4 * Side, 3 * Side);
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == '#')
                    made.Set((x * Side) + 5, (y * Side) + 60);
            }
        }

        _ = made.Write(out var tiles);

        var share = map.Count(c => c == '#') / 12.0;
        Assert.Equal((share, pieces, share), (tiles.Changed01, tiles.Pieces, tiles.Covered01));
    }

    [Fact]
    public void The_last_column_and_row_count_as_tiles_but_cover_only_what_is_there()
    {
        // 3 by 2 tiles, of which the last is 2 by 6 pixels, and 2 by 1 of 128.
        var made = new Made(130, 70);
        made.Set(129, 69);

        _ = made.Write(out var tiles);

        Assert.Equal(new PictureTiles(1 / 6.0, 1 / 2.0, 1, 12 / 9_100.0), tiles);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_changes_count_as_a_plain_search_does_and_the_picture_is_written_whole(int seed)
    {
        var random = new Random(seed);
        var (width, height) = (random.Next(1, 400), random.Next(1, 300));
        var made = new Made(width, height);
        for (var round = 0; round < 20; round++)
        {
            for (var i = random.Next(0, 30); i > 0; i--)
                made.Set(random.Next(width), random.Next(height), (uint)random.Next(3));
            var places = made.Differing().ToList();

            var isNew = made.Write(out var tiles);

            Assert.Equal(places.Count > 0, isNew);
            Assert.Empty(made.Differing());
            Assert.Equal((Share(Side), Share(2 * Side)), (tiles.Changed01, tiles.ChangedOfDouble01));
            var tileCount = places.Select(p => (p.X / Side, p.Y / Side)).Distinct().ToList();
            Assert.InRange(tiles.Pieces, Math.Min(1, tileCount.Count), tileCount.Count);
            // Rectangles that hold only changed tiles and don't overlap cover exactly those.
            var covered = tileCount.Sum(t => (long)Math.Min(Side, width - (t.Item1 * Side))
                * Math.Min(Side, height - (t.Item2 * Side)));
            Assert.Equal((double)covered / (width * height), tiles.Covered01, 1e-12);

            double Share(int side) => (double)places.Select(p => (p.X / side, p.Y / side)).Distinct().Count()
                / (((width + side - 1) / side) * ((height + side - 1) / side));
        }
    }

    [Fact]
    public void No_mark_of_a_place_is_left_once_it_was_counted()
    {
        var tiles = new ChangedTiles(256, 128);
        var (row, before) = (new byte[256 * 4], new byte[256 * 4]);
        row[^1] = 1;
        tiles.CopyRow(row, before, 100);
        // The control.
        Assert.False(tiles.IsClear);

        Assert.Equal(1, tiles.Take().Pieces);

        Assert.True(tiles.IsClear);
        before[0] = 1;
        tiles.CopyRow(row, before, 100);
        tiles.Clear();
        Assert.True(tiles.IsClear);
    }

    /// <summary>
    /// Half a millisecond is the most that the counting may cost. Not part of a normal run, and only with nothing else
    /// running: <c>DOTNET_TieredCompilation=0 Umbrapen.Core.Tests -explicit only -showLiveOutput</c>. Without that
    /// setting .NET compiles the shrinking by what it saw at run time, once well and once badly, and its difference of up
    /// to 8 ms hides what the counting costs (ADR 0016, "More figures").
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData(1920, 1080, "all")]
    [InlineData(1920, 1080, "left edge")] // Each row differs at once, and all the rest of it is compared for nothing.
    [InlineData(1920, 1080, "right edge")]
    [InlineData(1920, 1080, "chessboard")] // The most pieces.
    [InlineData(1920, 1080, "a tenth")]
    [InlineData(2560, 1440, "all")]
    [InlineData(2560, 1440, "left edge")]
    [InlineData(2560, 1440, "right edge")]
    [InlineData(2560, 1440, "chessboard")]
    [InlineData(2560, 1440, "a tenth")]
    public void Counting_costs_less_than_half_a_millisecond(int width, int height, string change)
    {
        const int Rounds = 200;
        var shrinker = new PictureShrinker(width, height, 1920);
        uint[][] sources = [new uint[width * height], new uint[width * height]];
        for (var i = 0; i < sources[1].Length; i++)
        {
            var (x, y) = (i % width * shrinker.Width / width, i / width * shrinker.Height / height);
            var isChanged = change switch
            {
                "left edge" => x < 4,
                "right edge" => x >= shrinker.Width - 4,
                "chessboard" => ((x / Side) + (y / Side)) % 2 == 0,
                "a tenth" => x is >= 600 and < 1_200 && y is >= 300 and < 650,
                _ => true,
            };
            sources[1][i] = isChanged ? 0xFFFF_FFFF : 0;
        }

        var destination = new uint[shrinker.Width * shrinker.Height];
        var (plain, counted) = (new double[Rounds], new double[Rounds]);
        // In turns, so that both see the same PC, and each goes first as often as the other, with either picture.
        for (var i = 0; i < Rounds * 2; i++)
        {
            var picture = i / 4 % 2;
            var isPlain = (i + (i / 2)) % 2 == 0;
            // Without being timed, the other picture first, so that both ways find the same to do.
            _ = Write(sources[1 - picture], isCounted: false);
            var from = Stopwatch.GetTimestamp();
            _ = Write(sources[picture], !isPlain);
            (isPlain ? plain : counted)[i / 2] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }

        Array.Sort(plain);
        Array.Sort(counted);
        var (without, with) = (plain[Rounds / 2], counted[Rounds / 2]);
        output.WriteLine($"{width} x {height}, {change}: {without:F2} ms without, {with:F2} with, {with - without:F2} more");
        Assert.InRange(with - without, double.MinValue, 0.5);

        bool Write(uint[] source, bool isCounted)
        {
            var from = MemoryMarshal.AsBytes<uint>(source);
            var to = MemoryMarshal.AsBytes(destination.AsSpan());
            return isCounted
                ? shrinker.Write(from, width * 4, to, shrinker.Width * 4, out _)
                : shrinker.Write(from, width * 4, to, shrinker.Width * 4);
        }
    }

    /// <summary>A made-up picture that isn't shrunk, and the one that was written last.</summary>
    private sealed class Made(int width, int height)
    {
        private readonly PictureShrinker _shrinker = new(width, height, 1920);
        private readonly uint[] _now = new uint[width * height];
        private readonly uint[] _last = new uint[width * height];

        public void Set(int x, int y, uint colour = 1) => _now[(y * width) + x] = colour;

        public IEnumerable<(int X, int Y)> Differing() =>
            Enumerable.Range(0, _now.Length).Where(i => _now[i] != _last[i]).Select(i => (i % width, i / width));

        public bool Write(out PictureTiles tiles) => _shrinker.Write(
            MemoryMarshal.AsBytes<uint>(_now), width * 4, MemoryMarshal.AsBytes(_last.AsSpan()), width * 4, out tiles);
    }
}
#endif
