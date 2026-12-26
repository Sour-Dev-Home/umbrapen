using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Umbrapen.Platform.Tests;

/// <summary>
/// Reading the PC's own network, which changes nothing. A failure may show no address and no name, so only yes or no is
/// asserted, never a list.
/// </summary>
public class NetworkReaderTests
{
    [Fact]
    public void Windows_answers_for_every_adapter_that_is_up()
    {
        var adapters = NetworkReader.Read().Adapters;

        var loopbacks = adapters.Where(a => a.Address.Equals(IPAddress.Loopback)).ToList();
        Assert.True(loopbacks.Count == 1, "Not one loopback address.");
        Assert.False(loopbacks[0].IsLan, "The loopback adapter counts as cable or Wi-Fi.");
        Assert.True(loopbacks[0].Category is null, "The loopback adapter has a network.");
        // Windows names a network for every adapter with a router. If this fails, the ids don't match any more.
        Assert.False(
            adapters.Any(a => a is { IsLan: true, HasRouter: true } && (a.Category is null || a.NetworkId is null)),
            "An adapter with a router has no network, or more than one.");
        Assert.False(adapters.Any(a => a.NetworkId == Guid.Empty), "An empty id.");
        // Whether the same network has the same id again, as the comparison once a second needs.
        Assert.True(adapters.SequenceEqual(NetworkReader.Read().Adapters), "A second look differs.");
    }

    /// <summary>
    /// The places of the fields in a row are ours, so this compares them with what Windows says elsewhere about the same
    /// adapters. A wrong place gives other numbers.
    /// </summary>
    [Fact]
    public void The_routes_fit_the_adapters()
    {
        var facts = NetworkReader.Read();

        foreach (var adapter in facts.Adapters)
        {
            var own = facts.Routes.Where(r => r.AdapterIndex == adapter.Index).ToList();
            Assert.True(
                own.Contains(new(adapter.Index, Ipv4Range.Of(adapter).First, adapter.PrefixLength)),
                "An adapter has no route to its own subnet.");
            Assert.True(
                own.Contains(new(adapter.Index, Ipv4Range.Number(adapter.Address), 32)),
                "An adapter has no route to its own address.");
            // An adapter's own address stands under the loopback adapter? Then every PC would be refused.
            Assert.True(
                facts.Routes.Where(r => r.Destination == Ipv4Range.Number(adapter.Address) && r.PrefixLength == 32)
                    .All(r => r.AdapterIndex == adapter.Index),
                "Another adapter has a route to this one's address.");
        }
    }

    /// <summary>Again a place of ours in Windows' row, compared with .NET's answer.</summary>
    [Fact]
    public void The_state_of_one_adapter_is_the_one_that_dotnet_gives()
    {
        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(one => one.Supports(NetworkInterfaceComponent.IPv4)).ToList();

        Assert.True(adapters.Count > 0, "No adapter.");
        Assert.True(
            adapters.All(one => AdapterState.IsDown(one.GetIPProperties().GetIPv4Properties().Index)
                == AdapterState.IsDown(one.OperationalStatus)),
            "An adapter is down in one answer only.");
        Assert.False(AdapterState.IsDown(int.MaxValue), "An adapter that doesn't exist is surely down.");
    }

    /// <summary>For each state: what a cable or Wi-Fi adapter counts as. Any other kind is never listened on.</summary>
    [Theory]
    [InlineData(OperationalStatus.Up, nameof(AdapterKind.Lan))]
    [InlineData(OperationalStatus.Down, nameof(AdapterKind.Down))]
    [InlineData(OperationalStatus.Testing, nameof(AdapterKind.Other))]
    [InlineData(OperationalStatus.Unknown, nameof(AdapterKind.Other))]
    [InlineData(OperationalStatus.Dormant, nameof(AdapterKind.Other))]
    [InlineData(OperationalStatus.NotPresent, nameof(AdapterKind.Down))]
    [InlineData(OperationalStatus.LowerLayerDown, nameof(AdapterKind.Down))]
    [InlineData((OperationalStatus)99, nameof(AdapterKind.Other))] // One that isn't known yet.
    public void An_unclear_state_is_neither_skipped_nor_listened_on(OperationalStatus status, string lan)
    {
        Assert.Equal(lan == nameof(AdapterKind.Down), AdapterState.IsDown(status));
        foreach (var type in Enum.GetValues<NetworkInterfaceType>())
        {
            var isLan = type is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
                or NetworkInterfaceType.Wireless80211;
            var expected = isLan || lan == nameof(AdapterKind.Down) ? lan : nameof(AdapterKind.Other);

            Assert.Equal(expected, AdapterState.KindOf(status, type).ToString());
        }
    }

    [Fact]
    public void An_adapter_that_came_up_before_the_routes_were_read_is_no_longer_down()
    {
        NetworkRoute[] routes = [new(4, 0, 0), new(4, 0xC0A8_0100, 24), new(5, 0, 0)];
        var asked = new List<int>();

        var down = NetworkReader.StillDown([4, 5, 6], routes, index =>
        {
            asked.Add(index);
            return index != 4;
        });

        Assert.DoesNotContain(4, down);
        Assert.Contains(5, down);
        // Without a route it makes no difference, so Windows isn't asked.
        Assert.Equal([4, 5], asked.Order());
    }

    [Theory]
    [InlineData(0x8000_0000)]
    [InlineData(uint.MaxValue)]
    public void An_impossible_count_is_no_answer_and_is_freed_too(uint count)
    {
        using var table = new Table([(3, 0xC0A8_0100, 24)]);
        table.SetCount(count);

        Assert.Throws<NetworkInformationException>(() => RouteTable.Read(table.Get, table.Free));

        Assert.Equal(1, table.TimesFreed);
    }

    [Fact]
    public void A_list_is_read_whole_and_freed_once()
    {
        using var table = new Table([(3, 0xC0A8_0100, 24), (40_000, 0, 0), (1, 0xFFFF_FFFF, 32)]);

        Assert.Equal(
            [new(3, 0xC0A8_0100, 24), new(40_000, 0, 0), new(1, 0xFFFF_FFFF, 32)],
            RouteTable.Read(table.Get, table.Free));

        Assert.Equal(1, table.TimesFreed);
    }

    [Fact]
    public void A_list_that_cannot_be_read_is_no_answer_and_is_freed_too()
    {
        using var table = new Table([(3, 0xC0A8_0100, 24), (4, 0, 0)]);
        table.SpoilLastRow();

        Assert.Throws<NetworkInformationException>(() => RouteTable.Read(table.Get, table.Free));

        Assert.Equal(1, table.TimesFreed);
    }

    [Theory]
    [InlineData(5u)] // ERROR_ACCESS_DENIED
    [InlineData(1168u)] // ERROR_NOT_FOUND
    public void An_error_of_Windows_is_no_answer_and_its_pointer_is_not_used(uint error)
    {
        var freed = 0;

        var failure = Assert.Throws<NetworkInformationException>(() => RouteTable.Read(
            (_, out table) =>
            {
                table = 0x10; // Reading or freeing it would end the process.
                return error;
            },
            _ => freed++));

        Assert.Equal(((int)error, 0), (failure.ErrorCode, freed));
    }

    [Fact]
    public void Success_without_a_list_is_no_answer() =>
        Assert.Throws<NetworkInformationException>(() => RouteTable.Read(
            (_, out table) =>
            {
                table = 0;
                return 0;
            },
            _ => Assert.Fail("Nothing to free.")));

    /// <summary>A list as Windows lays it out: a count, then rows of 104 bytes from the 8th byte on.</summary>
    private sealed class Table : IDisposable
    {
        private const int RowBytes = 104;
        private readonly nint _at;
        private readonly int _rows;

        public Table((int Index, uint Destination, byte Length)[] rows)
        {
            _rows = rows.Length;
            var bytes = new byte[8 + (rows.Length * RowBytes)];
            // What isn't read is noise.
            Array.Fill(bytes, (byte)0xAB);
            BitConverter.TryWriteBytes(bytes, rows.Length);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = bytes.AsSpan(8 + (i * RowBytes));
                BitConverter.TryWriteBytes(row[8..], rows[i].Index);
                BitConverter.TryWriteBytes(row[12..], (short)2);
                BitConverter.TryWriteBytes(row[16..], IPAddress.HostToNetworkOrder((int)rows[i].Destination));
                row[40] = rows[i].Length;
            }

            _at = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, _at, bytes.Length);
        }

        public int TimesFreed { get; private set; }

        public uint Get(ushort family, out nint table)
        {
            Assert.Equal(2, family);
            table = _at;
            return 0;
        }

        public void Free(nint table)
        {
            Assert.Equal(_at, table);
            TimesFreed++;
        }

        /// <summary>The last row says that it is an IPv6 route.</summary>
        public void SpoilLastRow() => Marshal.WriteInt16(_at, 8 + ((_rows - 1) * RowBytes) + 12, 23);

        public void SetCount(uint count) => Marshal.WriteInt32(_at, unchecked((int)count));

        public void Dispose() => Marshal.FreeHGlobal(_at);
    }
}
