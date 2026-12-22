using Umbrapen.Core.Pen;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>Hands what the user chose on the pen page to the parts of the agent that act on it.</summary>
internal static class ChosenSettings
{
    public static Action<PenSettings> For(Action<PenSettings> pen, TapKeys taps) => chosen =>
    {
        pen(chosen);
        taps.IsOn = chosen.TapsUndo;
        taps.AreToolsOn = chosen.ToolsFromIPad;
    };
}
