using Umbrapen.Core.Pen;
using Xunit;

namespace Umbrapen.Tests.Shared;

/// <summary>A monitor that doesn't exist, in Windows' desktop pixels, which count from the main monitor's corner.</summary>
internal sealed record MadeUpScreen(int Left, int Top, int Width, int Height, int ScalePercent, int RotationDeg = 0)
{
    public bool Holds(int x, int y) => x >= Left && x < Left + Width && y >= Top && y < Top + Height;
}

/// <summary>One to three made-up monitors side by side. The first one is the main one, whose corner is 0, 0.</summary>
internal sealed record MadeUpScreens(params MadeUpScreen[] All)
{
    /// <summary>What other people have on their desks. Places and sizes are in pixels, so they already hold the scaling.</summary>
    public static readonly IReadOnlyDictionary<string, MadeUpScreens> Table = new Dictionary<string, MadeUpScreens>
    {
        ["one, 100 %"] = new(new MadeUpScreen(0, 0, 1920, 1080, 100)),
        ["one small, 175 %"] = new(new MadeUpScreen(0, 0, 1367, 769, 175)),
        ["one laptop, 150 %"] = new(new MadeUpScreen(0, 0, 2256, 1504, 150)),
        ["one, 300 %"] = new(new MadeUpScreen(0, 0, 3840, 2160, 300)),
        ["one upright, 125 %"] = new(new MadeUpScreen(0, 0, 1440, 2560, 125, 90)),
        ["one very wide"] = new(new MadeUpScreen(0, 0, 5120, 1440, 100)),
        ["a larger one to the left"] = new(
            new MadeUpScreen(0, 0, 1920, 1080, 125), new MadeUpScreen(-2560, -360, 2560, 1440, 100)),
        ["one above, off centre"] = new(
            new MadeUpScreen(0, 0, 2560, 1440, 100), new MadeUpScreen(-640, -2160, 3840, 2160, 200)),
        ["one to the right that begins higher"] = new(
            new MadeUpScreen(0, 0, 1366, 768, 100), new MadeUpScreen(1366, -1392, 3840, 2160, 225)),
        ["an upright one to the left"] = new(
            new MadeUpScreen(0, 0, 3840, 2160, 200), new MadeUpScreen(-1440, -200, 1440, 2560, 100, 270)),
        ["one below"] = new(
            new MadeUpScreen(0, 0, 2880, 1800, 250), new MadeUpScreen(300, 1800, 1920, 1080, 100)),
        ["left and above"] = new(
            new MadeUpScreen(0, 0, 1920, 1080, 100), new MadeUpScreen(-1080, -840, 1080, 1920, 150, 90),
            new MadeUpScreen(0, -1200, 1920, 1200, 100)),
        ["left and right"] = new(
            new MadeUpScreen(0, 0, 2560, 1440, 150), new MadeUpScreen(-1920, 200, 1920, 1080, 100),
            new MadeUpScreen(2560, -400, 3840, 2160, 300)),
        ["the main one upright between two"] = new(
            new MadeUpScreen(0, 0, 1200, 1920, 100, 270), new MadeUpScreen(-3840, 0, 3840, 2160, 175),
            new MadeUpScreen(1200, 420, 1920, 1080, 100)),
    };

    public static TheoryData<string> Names => [.. Table.Keys];

    public MadeUpScreen Main => All[0];

    /// <summary>The corner of all monitors together, in desktop pixels: 0 or less.</summary>
    public (int Left, int Top) Corner => (All.Min(s => s.Left), All.Min(s => s.Top));

    /// <summary>The main monitor as the pen is given it: counted from the corner of all.</summary>
    public PenRegion Pen => new(-Corner.Left, -Corner.Top, Main.Width, Main.Height);

    /// <summary>Which monitor a place of the pen is on, or null when it is beside them all.</summary>
    public MadeUpScreen? At(int penX, int penY) =>
        All.SingleOrDefault(s => s.Holds(penX + Corner.Left, penY + Corner.Top));
}
