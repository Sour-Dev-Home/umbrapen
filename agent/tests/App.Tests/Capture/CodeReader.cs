using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Umbrapen.App.Tests.Capture;

/// <summary>Reads what the compiled code of our DLLs names, and runs none of it.</summary>
internal static class CodeReader
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
        | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> _codes = typeof(OpCodes).GetFields()
        .Select(field => (OpCode)field.GetValue(null)!).ToDictionary(code => code.Value);

    /// <summary>The DLLs of the program beside the tests, of either kind of build.</summary>
    public static Assembly[] Ours { get; } = [.. Directory
        .GetFiles(Path.GetDirectoryName(typeof(ScreenPictures).Assembly.Location)!, "Umbrapen*.dll")
        .Select(Path.GetFileNameWithoutExtension)
        .Where(name => !name!.EndsWith(".Tests", StringComparison.Ordinal) && name != "Umbrapen.CrashChild")
        .Select(name => Assembly.Load(name!))];

    /// <summary>
    /// The methods outside of these types whose code names one of them: its methods, itself, or as a generic argument.
    /// </summary>
    public static string[] UsersOf(Type[] types, params Assembly[] dlls) => Where(
        dlls, type => !IsIn(type, types), named => TypesOf(named).Any(type => IsIn(type, types)));

    /// <summary>The methods whose code names a method for which this is true.</summary>
    public static string[] CallersOf(Func<MethodBase, bool> isIt, params Assembly[] dlls) =>
        Where(dlls, _ => true, named => named is MethodBase method && isIt(method));

    private static string[] Where(Assembly[] dlls, Func<Type, bool> isLookedAt, Func<MemberInfo, bool> isIt) =>
    [
        .. (from dll in dlls
            from type in dll.GetTypes()
            where isLookedAt(type)
            from method in type.GetMethods(All).Concat<MethodBase>(type.GetConstructors(All))
            where NamedIn(method).Any(isIt)
            select InTheSource(type, method.Name)).Distinct().Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// The compiler puts a lambda into a type inside its own, as "&lt;Method&gt;b__0", and an async method into a type of its
    /// own, as "&lt;Method&gt;d__0" with a MoveNext.
    /// </summary>
    private static string InTheSource(Type type, string method)
    {
        if (method == nameof(IAsyncStateMachine.MoveNext) && type.Name.StartsWith('<'))
            method = type.Name;
        while (type.Name.StartsWith('<') && type.DeclaringType is { } outer)
            type = outer;
        var end = method.IndexOf('>', StringComparison.Ordinal);
        return $"{type.FullName}.{(method.StartsWith('<') && end > 1 ? method[1..end] : method)}";
    }

    private static bool IsIn(Type? type, Type[] types)
    {
        for (; type is not null; type = type.DeclaringType)
        {
            if (types.Contains(type.IsGenericType ? type.GetGenericTypeDefinition() : type))
                return true;
        }

        return false;
    }

    private static IEnumerable<Type> TypesOf(MemberInfo named) => named switch
    {
        Type type => Within(type),
        MethodInfo { IsGenericMethod: true } method => [.. Within(method.DeclaringType), .. method.GetGenericArguments().SelectMany(Within)],
        _ => Within(named.DeclaringType),
    };

    private static IEnumerable<Type> Within(Type? type) => type switch
    {
        null => [],
        { HasElementType: true } => Within(type.GetElementType()),
        { IsGenericType: true } => [type, .. type.GetGenericArguments().SelectMany(Within)],
        _ => [type],
    };

    /// <summary>Every method, constructor and type that the code of this one names.</summary>
    private static IEnumerable<MemberInfo> NamedIn(MethodBase method)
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
            if (opcode.OperandType is OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType
                && method.Module.ResolveMember(BitConverter.ToInt32(code, at), ofType, ofMethod) is { } named)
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
