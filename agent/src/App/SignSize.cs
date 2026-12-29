#if DEBUG
namespace Umbrapen.App;

/// <summary>How large the sign is now, in pixels.</summary>
/// <param name="Width">In the form that it has now.</param>
/// <param name="Height">In the form that it has now.</param>
/// <param name="OpenWidth">With its words. The small form stands at one end of that.</param>
internal readonly record struct SignSize(int Width, int Height, int OpenWidth);
#endif
