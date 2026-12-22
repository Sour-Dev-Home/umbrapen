using System.Runtime.InteropServices;
using Umbrapen.Core.Keys;

namespace Umbrapen.Injection.Tests;

/// <summary>What would be handed to Windows. Nothing here sends a key.</summary>
public sealed class SyntheticKeyboardTests
{
    // Shift, Ctrl, Alt and the two Windows keys.
    [Theory]
    [InlineData(0x10)]
    [InlineData(0x11)]
    [InlineData(0x12)]
    [InlineData(0x5B)]
    [InlineData(0x5C)]
    public void Each_modifier_counts_as_held_while_it_is_down(int key) => Assert.True(
        SyntheticKeyboard.AnyModifierHeld(asked => asked == key ? short.MinValue : (short)0));

    // 1 is "pressed since the last call", which is not held.
    [Fact]
    public void No_modifier_is_held_when_none_is_down() =>
        Assert.False(SyntheticKeyboard.AnyModifierHeld(_ => 1));

    [Fact]
    public void Each_stroke_becomes_a_keyboard_input_by_its_virtual_key_code()
    {
        var inputs = SyntheticKeyboard.ToInputs([new KeyStroke(0x5A, false), new KeyStroke(0x5A, true)]);

        Assert.Equal(
            [(1u, (ushort)0x5A, (ushort)0, 0u), (1u, (ushort)0x5A, (ushort)0, 2u)],
            inputs.Select(i => (i.Type, i.Keyboard.VirtualKey, i.Keyboard.ScanCode, i.Keyboard.Flags)));
        // What SendInput is told an INPUT measures in 64-bit Windows.
        Assert.Equal(40, Marshal.SizeOf<NativeMethods.Input>());
    }
}
