namespace TierFence;

/// <summary>
/// Thrown while serializing when an item is newer than the cutoff of a delayed tier. It means the
/// query that loaded the item did not filter by <see cref="TierPolicy.GetCutoff"/>.
/// </summary>
public sealed class UnreleasedItemException : InvalidOperationException
{
    internal UnreleasedItemException(Type itemType, DateTimeOffset? anchor, Tier tier)
        : base($"A {itemType.Name} with release time {anchor?.ToString("O", System.Globalization.CultureInfo.InvariantCulture) ?? "(none)"} is not released to tier \"{tier.Name}\" yet. "
            + "Filter the query with TierPolicy.GetCutoff(tier) so delayed tiers never load newer items.")
    {
        ItemType = itemType;
        Anchor = anchor;
        Tier = tier;
    }

    /// <summary>The type of the unreleased item.</summary>
    public Type ItemType { get; }

    /// <summary>The item's <see cref="DelayAnchorAttribute"/> value.</summary>
    public DateTimeOffset? Anchor { get; }

    /// <summary>The tier the item was being written for.</summary>
    public Tier Tier { get; }
}
