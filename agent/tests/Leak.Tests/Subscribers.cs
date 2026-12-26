using System.Reflection;

namespace Umbrapen.Leak.Tests;

/// <summary>Counts who listens to the events of these objects, by looking into their fields.</summary>
internal static class Subscribers
{
    public static int Of(params object[] owners) => owners.Sum(owner => FieldsOf(owner.GetType())
        .Sum(field => (field.GetValue(owner) as MulticastDelegate)?.GetInvocationList().Length ?? 0));

    private static IEnumerable<FieldInfo> FieldsOf(Type type)
    {
        for (var at = type; at is not null; at = at.BaseType)
        {
            foreach (var field in at.GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType.IsSubclassOf(typeof(MulticastDelegate)))
                    yield return field;
            }
        }
    }
}
