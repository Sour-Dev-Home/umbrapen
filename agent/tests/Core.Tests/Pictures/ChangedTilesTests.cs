using System.Diagnostics;
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Core.Tests.Pictures;

/// <summary>How much of a picture is new in tiles, counted while it is written over the one before.</summary>
public sealed class ChangedTilesTests
{
    private const int Side = 64;

    public static TheoryData<int> Seeds => LongRun.Seeds(usually: 5);

#if DEBUG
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

#endif
    [Fact]
    public void No_mark_of_a_place_is_left_once_it_was_taken_or_counted()
    {
        var tiles = new ChangedTiles(256, 128);
        var (row, before) = (new byte[256 * 4], new byte[256 * 4]);
        row[^1] = 1;
        tiles.CopyRow(row, before, 100);
        // The control.
        Assert.False(tiles.IsClear);

        Assert.True(tiles.TryTake(out _));

        Assert.True(tiles.IsClear);
#if DEBUG
        before[^1] = 0;
        tiles.CopyRow(row, before, 100);
        Assert.Equal(1, tiles.Take().Pieces);
        Assert.True(tiles.IsClear);
#endif
        before[0] = 1;
        tiles.CopyRow(row, before, 100);
        tiles.Clear();
        Assert.True(tiles.IsClear);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Copying_a_part_marks_the_tiles_that_differ_in_it_and_touches_nothing_else(int seed)
    {
        var random = new Random(seed);
        var (width, height) = (random.Next(1, 400), random.Next(1, 300));
        var tiles = new ChangedTiles(width, height);
        var (now, before) = (new uint[width * height], new uint[width * height]);
        for (var round = 0; round < 20; round++)
        {
            for (var i = random.Next(0, 30); i > 0; i--)
                now[random.Next(now.Length)] = (uint)random.Next(3);
            var part = RandomPart(random, width, height);
            var expected = (uint[])before.Clone();
            var changed = new HashSet<(int, int)>();
            for (var i = 0; i < now.Length; i++)
            {
                var (x, y) = (i % width, i / width);
                if (now[i] == before[i] || !part.Contains(new PenRegion(x, y, 1, 1)))
                    continue;
                expected[i] = now[i];
                changed.Add((x / Side, y / Side));
            }

            var isNew = tiles.CopyPart(
                MemoryMarshal.AsBytes<uint>(now)[(((part.Top * width) + part.Left) * 4)..], width * 4, part,
                MemoryMarshal.AsBytes(before.AsSpan()), width * 4);

            Assert.Equal(changed.Count > 0, isNew);
            Assert.Equal(expected, before);
            // The rectangles hold each changed tile once, and nothing else.
            var taken = new List<(int, int)>();
            while (tiles.TryTake(out var piece))
            {
                Assert.True(new PenRegion(0, 0, width, height).Contains(piece));
                Assert.Equal((0, 0), (piece.Left % Side, piece.Top % Side));
                for (var y = piece.Top; y < piece.Top + piece.Height; y += Side)
                {
                    for (var x = piece.Left; x < piece.Left + piece.Width; x += Side)
                        taken.Add((x / Side, y / Side));
                }
            }

            Assert.Equal(changed.Order(), taken.Order());
            Assert.True(tiles.IsClear);
        }
    }

    [Fact]
    public void Rectangles_go_to_the_right_first_and_then_down_and_end_at_the_edge()
    {
        // 3 by 2 tiles: "##." over "###", of which the last column is 2 wide and the last row 6 high.
        var tiles = new ChangedTiles(130, 70);
        byte[] row = [1, 0, 0, 0];
        foreach (var (x, y) in new[] { (0, 0), (127, 63), (0, 69), (64, 64), (129, 64) })
            tiles.CopyRow(row, new byte[4], y, x);

        Assert.True(tiles.TryTake(out var first));
        Assert.True(tiles.TryTake(out var second));

        Assert.Equal((new PenRegion(0, 0, 128, 70), new PenRegion(128, 64, 2, 6)), (first, second));
        Assert.False(tiles.TryTake(out _));
    }

    [Fact]
    public void Marks_of_another_one_are_added_and_stay_there_too()
    {
        var (one, two) = (new ChangedTiles(200, 64), new ChangedTiles(200, 64));
        one.CopyRow([1, 0, 0, 0], new byte[4], 0, 0);
        two.CopyRow([1, 0, 0, 0], new byte[4], 0, 199);

        one.Add(two);

        Assert.True(one.TryTake(out var first));
        Assert.True(one.TryTake(out var second));
        Assert.Equal((0, 192), (first.Left, second.Left));
        Assert.True(one.IsClear);
        Assert.False(two.IsClear);
    }

    [Theory]
    [InlineData(1, 0, 10, 10)]
    [InlineData(0, 1, 10, 10)]
    [InlineData(-1, 0, 2, 2)]
    public void A_part_that_is_not_in_the_picture_is_refused(int left, int top, int width, int height)
    {
        var tiles = new ChangedTiles(10, 10);
        var pixels = new byte[4_000];

        Assert.Throws<ArgumentOutOfRangeException>(
            () => tiles.CopyPart(pixels, 40, new PenRegion(left, top, width, height), new byte[400], 40));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PictureShrinker(10, 10, 5).WritePart(
            pixels, 40, new byte[400], 20, new PenRegion(left, top, width, height)));
    }

    /// <summary>
    /// ADR 0023, step 1: a part alone gives the bytes of the whole, and the same tiles count as changed.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Shrinking_only_the_changed_parts_gives_the_picture_that_shrinking_all_gives(int seed)
    {
        var random = new Random(seed);
        var (width, height) = (random.Next(1, 500), random.Next(1, 400));
        // As it is, a little smaller and much smaller.
        foreach (var maxSide in new[] { 500, random.Next(200, 500), random.Next(1, 200) })
        {
            var (parts, whole) = (
                new PictureShrinker(width, height, maxSide), new PictureShrinker(width, height, maxSide));
            var source = new uint[width * height];
            var (made, expected) = (new uint[whole.Width * whole.Height], new uint[whole.Width * whole.Height]);
            for (var round = 0; round < 10; round++)
            {
                var changed = Enumerable.Range(0, random.Next(1, 5)).Select(_ => RandomPart(random, width, height));
                var places = changed.ToList();
                foreach (var part in places)
                {
                    for (var i = random.Next(0, 200); i > 0; i--)
                    {
                        var (x, y) = (part.Left + random.Next(part.Width), part.Top + random.Next(part.Height));
                        source[(y * width) + x] = (uint)random.Next();
                    }
                }

                var isNew = false;
                foreach (var part in places)
                {
                    isNew |= parts.WritePart(
                        MemoryMarshal.AsBytes<uint>(source), width * 4, MemoryMarshal.AsBytes(made.AsSpan()),
                        parts.Width * 4, part);
                }

                var isExpectedNew = whole.WritePart(
                    MemoryMarshal.AsBytes<uint>(source), width * 4, MemoryMarshal.AsBytes(expected.AsSpan()),
                    whole.Width * 4, new PenRegion(0, 0, width, height));

                Assert.Equal(expected, made);
                Assert.Equal(isExpectedNew, isNew);
#if DEBUG
                Assert.Equal(whole.TakeTiles(), parts.TakeTiles());
#endif
            }
        }
    }

    [Fact]
    public void A_change_outside_the_part_is_not_looked_for()
    {
        var shrinker = new PictureShrinker(200, 200, 100);
        var (source, made) = (new uint[200 * 200], new uint[100 * 100]);
        (source[0], source[^1]) = (0xFFFF_FFFF, 0xFFFF_FFFF);

        Assert.True(shrinker.WritePart(
            MemoryMarshal.AsBytes<uint>(source), 800, MemoryMarshal.AsBytes(made.AsSpan()), 400,
            new PenRegion(0, 0, 10, 10)));

        Assert.NotEqual(0u, made[0]);
        Assert.Equal(0u, made[^1]);
    }

    private static PenRegion RandomPart(Random random, int width, int height)
    {
        var (left, top) = (random.Next(width), random.Next(height));
        return new PenRegion(left, top, random.Next(1, width - left + 1), random.Next(1, height - top + 1));
    }

#if DEBUG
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
        TestContext.Current.TestOutputHelper!.WriteLine(
            $"{width} x {height}, {change}: {without:F2} ms without, {with:F2} with, {with - without:F2} more");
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
#endif
}
