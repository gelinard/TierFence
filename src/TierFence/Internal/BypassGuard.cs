using System.Text.Json.Serialization.Metadata;

namespace TierFence.Internal;

/// <summary>
/// The serializing callback that <see cref="TierFenceGuard"/> installs. It remembers the callback it
/// replaced, so tier options built from protected options can put the original back.
/// </summary>
internal sealed class BypassGuard(Type type, Action<object>? previous)
{
    public Action<object>? Previous { get; } = previous;

    /// <summary>Contract modifier that takes the guard off again, for options that must write fenced types in full.</summary>
    public static void Remove(JsonTypeInfo info)
    {
        if (info.OnSerializing?.Target is BypassGuard guard)
            info.OnSerializing = guard.Previous;
    }

    public void Throw(object item) =>
        throw new InvalidOperationException(
            $"{TypeNames.Short(type)} is [TierFenced] but is being serialized without TierFence, which would send every property to every caller. "
            + "Return it with TierFenceResults.Ok(...), from an endpoint group with WithTierFence(), or serialize it with TierPolicy.GetSerializerOptions(tier).");
}
