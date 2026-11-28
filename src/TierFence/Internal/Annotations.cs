using System.Reflection;

namespace TierFence.Internal;

internal readonly record struct Annotation(string? Gate, bool IsPublic, bool IsDelayAnchor)
{
    public bool IsEmpty => Gate is null && !IsPublic && !IsDelayAnchor;

    /// <summary>Exactly one of [Gate] or [Public].</summary>
    public bool IsValid => IsPublic != (Gate is not null);
}

internal static class Annotations
{
    public static bool IsFenced(Type type) => type.IsDefined(typeof(TierFencedAttribute), inherit: true);

    public static Annotation Read(ICustomAttributeProvider? provider) =>
        provider is null
            ? default
            : new Annotation(
                Find<GateAttribute>(provider)?.Feature,
                Find<PublicAttribute>(provider) is not null,
                Find<DelayAnchorAttribute>(provider) is not null);

    // ICustomAttributeProvider.GetCustomAttributes ignores `inherit` on properties;
    // the Attribute-based lookup for members does not.
    private static T? Find<T>(ICustomAttributeProvider provider)
        where T : Attribute =>
        provider is MemberInfo member
            ? member.GetCustomAttribute<T>(inherit: true)
            : provider.GetCustomAttributes(typeof(T), inherit: true).OfType<T>().FirstOrDefault();
}
