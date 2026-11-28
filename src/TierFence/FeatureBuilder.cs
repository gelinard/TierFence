namespace TierFence;

/// <summary>Second half of <c>Feature("name").From("tier")</c>.</summary>
public sealed class FeatureBuilder
{
    private readonly TierFenceBuilder _owner;
    private readonly string _name;

    internal FeatureBuilder(TierFenceBuilder owner, string name)
    {
        _owner = owner;
        _name = name;
    }

    /// <summary>Unlocks the feature for <paramref name="tier"/> and every tier above it.</summary>
    /// <param name="tier">The lowest tier that gets the feature.</param>
    public TierFenceBuilder From(string tier)
    {
        ArgumentNullException.ThrowIfNull(tier);
        return _owner.AddFeature(_name, tier);
    }
}
