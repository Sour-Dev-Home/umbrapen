#if DEBUG
namespace Umbrapen.Core.Pictures;

/// <summary>How much of a picture would go again if it went in tiles, for mirroring's figures. No place is in it.</summary>
/// <param name="Changed01">The share of the tiles of <see cref="ChangedTiles.Side"/> pixels that hold a change.</param>
/// <param name="ChangedOfDouble01">The same for tiles twice as wide and high.</param>
/// <param name="Pieces">Into how many rectangles the changed smaller tiles are joined.</param>
/// <param name="Covered01">The share of the picture's pixels that these rectangles cover.</param>
public readonly record struct PictureTiles(double Changed01, double ChangedOfDouble01, int Pieces, double Covered01);
#endif
