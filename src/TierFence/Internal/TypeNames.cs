namespace TierFence.Internal;

internal static class TypeNames
{
    /// <summary>Short, readable name for error messages: <c>Outer.Inner</c>, <c>Page&lt;Reading&gt;</c>, <c>Reading?</c>.</summary>
    public static string Short(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
            return Short(inner) + "?";

        var name = type.Name;
        var tick = name.IndexOf('`', StringComparison.Ordinal);
        if (tick >= 0)
            name = $"{name[..tick]}<{string.Join(", ", type.GetGenericArguments().Select(Short))}>";

        return type.IsNested && !type.IsGenericParameter && type.DeclaringType is { } outer
            ? $"{Short(outer)}.{name}"
            : name;
    }

    /// <summary>Namespace-qualified name used as a key in the catalog.</summary>
    public static string Qualified(Type type) =>
        string.IsNullOrEmpty(type.Namespace) ? Short(type) : $"{type.Namespace}.{Short(type)}";
}
