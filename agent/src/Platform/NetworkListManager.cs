using System.Runtime.InteropServices;

namespace Umbrapen.Platform;

/// <summary>
/// Windows' list of networks: declarations from <c>netlistmgr.h</c>, Windows SDK 10.0.26100.0. A method that isn't used
/// only keeps its place in the order, without its parameters: never call one named <c>Slot</c>.
/// </summary>
internal static class NetworkListManager
{
    private static readonly Guid ClassId = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

    public static IManager Create() => (IManager)Activator.CreateInstance(Type.GetTypeFromCLSID(ClassId, true)!)!;

    [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    internal interface IManager
    {
        void SlotGetNetworks();
        void SlotGetNetwork();
        IConnections GetNetworkConnections();
    }

    [ComImport, Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    internal interface IConnections
    {
        void SlotNewEnum();

        [PreserveSig]
        int Next(uint count, out IConnection? connection, out uint fetched);
    }

    [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    internal interface IConnection
    {
        INetwork GetNetwork();
        void SlotIsConnectedToInternet();
        void SlotIsConnected();
        void SlotGetConnectivity();
        void SlotGetConnectionId();
        Guid GetAdapterId();
    }

    [ComImport, Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    internal interface INetwork
    {
        void SlotGetName();
        void SlotSetName();
        void SlotGetDescription();
        void SlotSetDescription();
        void SlotGetNetworkId();
        void SlotGetDomainType();
        void SlotGetNetworkConnections();
        void SlotGetTimeCreatedAndConnected();
        void SlotIsConnectedToInternet();
        void SlotIsConnected();
        void SlotGetConnectivity();
        NetworkCategory GetCategory();
    }
}
