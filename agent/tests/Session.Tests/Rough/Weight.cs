using System.Reflection;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// How much memory objects hold, by following their fields. Unlike the size of the whole heap it doesn't depend on other
/// tests or on when garbage is collected. It leaves out what belongs to the tests, and threads and timers, from which
/// everything can be reached.
/// </summary>
internal static class Weight
{
    private const int ObjectBytes = 24;

    private static readonly Dictionary<Type, FieldInfo[]> FieldsOfTypes = [];

    public static long Of(params object[] roots)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var next = new Stack<object>(roots);
        var bytes = 0L;
        while (next.TryPop(out var one))
        {
            if (IsLeftOut(one) || !seen.Add(one))
                continue;
            bytes += ObjectBytes;
            if (one is string text)
            {
                bytes += text.Length * sizeof(char);
            }
            else if (one is Array array)
            {
                bytes += SizeOf(array);
                if (!IsPlain(array.GetType().GetElementType()!))
                {
                    foreach (var item in array)
                        Push(item, next);
                }
            }
            else
            {
                Follow(one, next);
            }
        }

        return bytes;
    }

    private static void Follow(object one, Stack<object> next)
    {
        foreach (var field in Fields(one.GetType()))
        {
            if (!IsPlain(field.FieldType))
                Push(field.GetValue(one), next);
        }
    }

    // A struct is copied into a box here, and its fields are followed like those of an object.
    private static void Push(object? value, Stack<object> next)
    {
        if (value is not null)
            next.Push(value);
    }

    private static long SizeOf(Array array) =>
        array.GetType().GetElementType() is { IsPrimitive: true } ? Buffer.ByteLength(array) : array.LongLength * 8;

    private static bool IsPlain(Type type) =>
        type.IsPrimitive || type.IsEnum || type.IsPointer || type.IsByRefLike || type.IsFunctionPointer;

    private static bool IsLeftOut(object one) =>
        one.GetType().Assembly == typeof(Weight).Assembly
        || one is MemberInfo or Assembly or Module or Thread or Task or WaitHandle or CancellationTokenSource
            or ITimer or ExecutionContext;

    private static FieldInfo[] Fields(Type type)
    {
        if (FieldsOfTypes.TryGetValue(type, out var known))
            return known;
        var fields = new List<FieldInfo>();
        for (var at = type; at is not null; at = at.BaseType)
        {
            fields.AddRange(at.GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        }

        return FieldsOfTypes[type] = [.. fields];
    }
}
