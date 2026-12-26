using System.Net.NetworkInformation;

namespace Umbrapen.Platform;

/// <summary>Whether an adapter is surely down (<c>docs/raw-sources/ms-route-table-and-adapter-state.md</c>).</summary>
internal static class AdapterState
{
    private const int WithoutStatistics = 2; // MibIfEntryNormalWithoutStatistics

    /// <summary>Only the states in which Windows says that nothing passes: an unclear one is not down.</summary>
    public static bool IsDown(OperationalStatus status) =>
        status is OperationalStatus.Down or OperationalStatus.NotPresent or OperationalStatus.LowerLayerDown;

    /// <summary>
    /// What an adapter counts as. In an unclear state it isn't skipped: it can be in the way, but is never listened on.
    /// </summary>
    public static AdapterKind KindOf(OperationalStatus status, NetworkInterfaceType type)
    {
        if (IsDown(status))
            return AdapterKind.Down;
        var isLan = type is NetworkInterfaceType.Ethernet
            or NetworkInterfaceType.GigabitEthernet
            or NetworkInterfaceType.Wireless80211;
        return isLan && status == OperationalStatus.Up ? AdapterKind.Lan : AdapterKind.Other;
    }

    /// <summary>Asks Windows about one adapter now. Without an answer it isn't surely down.</summary>
    public static bool IsDown(int index)
    {
        var row = new NativeMethods.AdapterRow { Index = index };
        return NativeMethods.GetAdapter(WithoutStatistics, ref row) == 0 && IsDown((OperationalStatus)row.Status);
    }
}
