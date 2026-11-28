using System.Text.Json.Serialization.Metadata;

namespace TierFence.Internal;

internal static class FenceModifier
{
    internal const string WriteOnlyMessage =
        "TierFence serializer options are for writing responses only. Deserialize requests with your own options and a separate input type.";

    /// <summary>
    /// Builds the contract modifier for one tier. It captures only the tier, the feature map and the
    /// release check, never per-request state, because the serializer caches contracts per options instance.
    /// </summary>
    /// <param name="tier">The tier the options write for.</param>
    /// <param name="featureRanks">Feature name to the rank of the tier that unlocks it.</param>
    /// <param name="isReleased">Release check for a delayed tier; null when the tier has no delay.</param>
    public static Action<JsonTypeInfo> For(Tier tier, IReadOnlyDictionary<string, int> featureRanks, Func<DateTimeOffset?, bool>? isReleased) => info =>
    {
        if (info.Kind != JsonTypeInfoKind.Object || !Annotations.IsFenced(info.Type))
            return;

        Func<object, object?>? readAnchor = null;
        for (var i = info.Properties.Count - 1; i >= 0; i--)
        {
            var property = info.Properties[i];
            var annotation = Annotations.Read(property.AttributeProvider);

            // Read the anchor before a gate can remove its property from this tier's contract.
            if (annotation.IsDelayAnchor)
                readAnchor ??= property.Get;

            if (!IsVisible(annotation, tier.Rank, featureRanks))
                info.Properties.RemoveAt(i);
        }

        // Options built from protected base options inherit the bypass guard; these options are the sanctioned path.
        var previous = info.OnSerializing?.Target is BypassGuard guard ? guard.Previous : info.OnSerializing;

        if (isReleased is not null && readAnchor is not null)
        {
            var type = info.Type;
            info.OnSerializing = item =>
            {
                var anchor = (DateTimeOffset?)readAnchor(item);
                if (!isReleased(anchor))
                    throw new UnreleasedItemException(type, anchor, tier);
                previous?.Invoke(item);
            };
        }
        else
        {
            info.OnSerializing = previous;
        }

        info.OnDeserializing = static _ => throw new InvalidOperationException(WriteOnlyMessage);
    };

    // Anything that is not clearly public or clearly unlocked is hidden.
    private static bool IsVisible(Annotation annotation, int tierRank, IReadOnlyDictionary<string, int> featureRanks) =>
        annotation switch
        {
            { IsPublic: true, Gate: null } => true,
            { IsPublic: false, Gate: { } feature } => featureRanks.TryGetValue(feature, out var from) && from <= tierRank,
            _ => false,
        };
}
