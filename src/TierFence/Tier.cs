namespace TierFence;

/// <summary>A subscription tier. Tiers are ordered: rank 0 is the lowest.</summary>
/// <param name="Name">The tier name, as declared with <see cref="TierFenceBuilder.Tiers"/>.</param>
/// <param name="Rank">The tier's position, from 0 for the lowest tier upwards.</param>
public readonly record struct Tier(string Name, int Rank)
{
    /// <summary>Returns the tier name.</summary>
    public override string ToString() => Name;
}
