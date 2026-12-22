using System.Runtime.InteropServices;
using Umbrapen.Core.Keys;

namespace Umbrapen.Injection;

/// <summary>
/// The real keyboard of the PC, through <c>SendInput</c> (docs/raw-sources/ms-sendinput-and-desktops.md) and
/// <c>GetAsyncKeyState</c> (docs/raw-sources/ms-keyboard-state-and-keys.md). No hook is installed. No test calls it,
/// except for <see cref="ToInputs"/>.
/// </summary>
public sealed class SyntheticKeyboard : IKeyboard
{
    // VK_SHIFT, VK_CONTROL, VK_MENU (Alt), VK_LWIN and VK_RWIN.
    private static readonly int[] Modifiers = [0x10, 0x11, 0x12, 0x5B, 0x5C];

    // Windows answers "not held" also when it can't say, for one when a program of higher integrity is in front. Its
    // page for SendInput says that keys don't reach such a program either.
    public bool IsModifierHeld() => AnyModifierHeld(NativeMethods.GetAsyncKeyState);

    internal static bool AnyModifierHeld(Func<int, short> stateOf) => Modifiers.Any(key => stateOf(key) < 0);

    public int Send(ReadOnlySpan<KeyStroke> strokes)
    {
        var inputs = ToInputs(strokes);
        return (int)NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>());
    }

    internal static NativeMethods.Input[] ToInputs(ReadOnlySpan<KeyStroke> strokes)
    {
        var inputs = new NativeMethods.Input[strokes.Length];
        for (var i = 0; i < strokes.Length; i++)
        {
            inputs[i].Type = NativeMethods.InputKeyboard;
            // By virtual key code: no scan code, and no KEYEVENTF_SCANCODE.
            inputs[i].Keyboard.VirtualKey = strokes[i].VirtualKey;
            inputs[i].Keyboard.Flags = strokes[i].IsUp ? NativeMethods.KeyUp : 0;
        }

        return inputs;
    }
}
