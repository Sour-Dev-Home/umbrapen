using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Umbrapen.Platform.Capture;

namespace Umbrapen.App.Tests.Capture;

/// <summary>
/// Nothing in a release opens a monitor for its pictures or makes the source of them, whatever name a helper would have
/// (docs/release-listener-plan.md, step 14). It reads the code of our DLLs beside the tests, of either kind of build, and
/// runs none of it. A call by reflection isn't seen.
/// <para>
/// Step 15 turns mirroring on in a release, and changes this on purpose: then exactly one place there may do both.
/// </para>
/// </summary>
public sealed class NobodyCapturesTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
        | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> _codes = typeof(OpCodes).GetFields()
        .Select(field => (OpCode)field.GetValue(null)!).ToDictionary(code => code.Value);

    // By what they are, so that a second one is found too. Tests don't name the calls that read the screen.
    private static readonly Type[] _monitors = [.. typeof(IDesktopFrames).Assembly.GetTypes()
        .Where(type => type.IsClass && type.IsAssignableTo(typeof(IDesktopFrames)))];

    private static readonly Assembly[] _ours = [.. Directory
        .GetFiles(Path.GetDirectoryName(typeof(ScreenPictures).Assembly.Location)!, "Umbrapen*.dll")
        .Select(Path.GetFileNameWithoutExtension)
        .Where(name => !name!.EndsWith(".Tests", StringComparison.Ordinal) && name != "Umbrapen.CrashChild")
        .Select(name => Assembly.Load(name!))];

    [Fact]
    public void All_of_our_DLLs_are_looked_at()
    {
        Assert.Equal(
            ["Umbrapen", "Umbrapen.Core", "Umbrapen.Injection", "Umbrapen.Network", "Umbrapen.Platform", "Umbrapen.Session"],
            _ours.Select(dll => dll.GetName().Name).Order(StringComparer.Ordinal));
        Assert.Single(_monitors);
    }

    [Fact]
    public void Nothing_in_Platform_uses_the_real_monitor_but_itself() =>
        Assert.Empty(UsersOf(_monitors, typeof(IDesktopFrames).Assembly));

    [Fact]
    public void Nothing_in_a_release_opens_the_real_monitor()
    {
        var users = _ours.SelectMany(dll => UsersOf(_monitors, dll));
#if DEBUG
        // The control: a start option does it there.
        Assert.NotEmpty(users);
#else
        Assert.Empty(users);
#endif
    }

    [Fact]
    public void Nothing_in_a_release_makes_pictures_of_the_screen()
    {
        var users = _ours.SelectMany(dll => UsersOf([typeof(ScreenPictures)], dll));
#if DEBUG
        Assert.NotEmpty(users);
#else
        Assert.Empty(users);
#endif
    }

    /// <summary>The methods of a DLL, outside of these types, whose code names a method or constructor of them.</summary>
    private static string[] UsersOf(Type[] types, Assembly dll) =>
    [
        .. from type in dll.GetTypes()
           where !IsIn(type, types)
           from method in type.GetMethods(All).Concat<MethodBase>(type.GetConstructors(All))
           where NamedIn(method).Any(named => IsIn(named.DeclaringType, types))
           select $"{type.FullName}.{method.Name}",
    ];

    // The compiler puts a lambda into a type inside its own.
    private static bool IsIn(Type? type, Type[] types)
    {
        for (; type is not null; type = type.DeclaringType)
        {
            if (types.Contains(type.IsGenericType ? type.GetGenericTypeDefinition() : type))
                return true;
        }

        return false;
    }

    /// <summary>Every method and constructor that the code of this one names, called or made a delegate of.</summary>
    private static IEnumerable<MethodBase> NamedIn(MethodBase method)
    {
        var code = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        var ofType = method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
        var ofMethod = method.IsGenericMethod ? method.GetGenericArguments() : null;
        for (var at = 0; at < code.Length;)
        {
            // Two bytes after 0xFE (ECMA-335, III.1.2).
            var value = code[at] == 0xFE ? (short)(0xFE00 | code[at + 1]) : code[at];
            var opcode = _codes[value];
            at += opcode.Size;
            if (opcode.OperandType is OperandType.InlineMethod or OperandType.InlineTok
                && method.Module.ResolveMember(BitConverter.ToInt32(code, at), ofType, ofMethod) is MethodBase named)
            {
                yield return named;
            }

            at += opcode.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(code, at)),
                _ => 4,
            };
        }
    }
}
