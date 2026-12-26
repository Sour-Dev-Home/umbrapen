namespace Umbrapen.Platform;

/// <summary>One entry of Windows' list of IPv4 routes: which addresses the PC reaches through which adapter.</summary>
/// <param name="AdapterIndex">The adapter's <see cref="NetworkAdapter.Index"/>.</param>
/// <param name="Destination">An address of the destination, its first byte highest.</param>
/// <param name="PrefixLength">How many leading bits all addresses of the destination share.</param>
public readonly record struct NetworkRoute(int AdapterIndex, uint Destination, int PrefixLength);
