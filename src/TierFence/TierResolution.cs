namespace TierFence;

/// <summary>Why a caller got the tier they got.</summary>
public enum TierResolutionReason
{
    /// <summary>The caller is not signed in. They get the lowest tier.</summary>
    Anonymous,

    /// <summary>The caller's tier was found.</summary>
    Resolved,

    /// <summary>
    /// The caller is signed in but has no tier record. They get the lowest tier, and the
    /// ASP.NET Core integration logs a warning, because this usually means missing data.
    /// </summary>
    UnknownUser,
}

/// <summary>The outcome of <see cref="ITierResolver.ResolveAsync"/>.</summary>
/// <param name="Tier">The caller's tier. Ignored for <see cref="TierResolutionReason.Anonymous"/> and <see cref="TierResolutionReason.UnknownUser"/>, which always get the lowest tier.</param>
/// <param name="Reason">Why the caller got this tier.</param>
public readonly record struct TierResolution(Tier Tier, TierResolutionReason Reason)
{
    /// <summary>The caller is not signed in.</summary>
    public static TierResolution Anonymous => new(default, TierResolutionReason.Anonymous);

    /// <summary>The caller is signed in but has no tier record.</summary>
    public static TierResolution UnknownUser => new(default, TierResolutionReason.UnknownUser);

    /// <summary>The caller's tier was found.</summary>
    /// <param name="tier">A tier from the policy, for example from <see cref="TierPolicy.GetTier"/>.</param>
    public static TierResolution Resolved(Tier tier) => new(tier, TierResolutionReason.Resolved);
}
