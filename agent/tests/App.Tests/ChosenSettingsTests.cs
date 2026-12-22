using Umbrapen.Core.Keys;
using Umbrapen.Core.Pen;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>Where a choice on the pen page goes. No key is sent.</summary>
public sealed class ChosenSettingsTests
{
    [Fact]
    public void A_choice_reaches_the_pen_and_the_taps_switch()
    {
        var taps = new TapKeys(new NoKeyboard(), new World());
        List<PenSettings> pen = [];
        var apply = ChosenSettings.For(pen.Add, taps);
        var on = PenSettings.Default with { TapsUndo = true };
        var off = on with { TapsUndo = false };

        apply(on);
        Assert.True(taps.IsOn);
        apply(off);

        Assert.False(taps.IsOn);
        Assert.Equal([on, off], pen);
    }

    [Fact]
    public void The_switch_for_the_iPads_buttons_reaches_the_keys()
    {
        var taps = new TapKeys(new NoKeyboard(), new World());
        var apply = ChosenSettings.For(_ => { }, taps);

        apply(PenSettings.Default with { TapsUndo = false, ToolsFromIPad = true });
        Assert.True(taps.AreToolsOn);
        Assert.False(taps.IsOn);
        apply(PenSettings.Default);

        Assert.False(taps.AreToolsOn);
    }

    private sealed class NoKeyboard : IKeyboard
    {
        public bool IsModifierHeld() => false;

        public int Send(ReadOnlySpan<KeyStroke> strokes) => throw new NotSupportedException();
    }
}
