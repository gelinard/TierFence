using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TierFence.Internal;

namespace TierFence;

/// <summary>
/// Stops <see cref="TierFencedAttribute"/> types from being written with ordinary serializer options,
/// where every property would reach every caller.
/// </summary>
public static class TierFenceGuard
{
    /// <summary>
    /// Makes <paramref name="options"/> throw when asked to serialize a fenced type. The ASP.NET Core
    /// integration applies this to the app's response options; call it yourself for any other options
    /// that write responses, before they are first used.
    /// </summary>
    /// <param name="options">Options that must never write fenced types.</param>
    public static void Protect(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var resolver = options.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver();
        options.TypeInfoResolver = resolver.WithAddedModifier(AddGuard);
    }

    private static void AddGuard(JsonTypeInfo info)
    {
        if (info.Kind == JsonTypeInfoKind.Object && Annotations.IsFenced(info.Type) && info.OnSerializing?.Target is not BypassGuard)
            info.OnSerializing = new BypassGuard(info.Type, info.OnSerializing).Throw;
    }
}
