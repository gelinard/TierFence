namespace TierFence;

/// <summary>
/// Marks the <see cref="DateTimeOffset"/> property that decides when an item is released to
/// delayed tiers. An item whose anchor is null counts as not released.
/// </summary>
/// <remarks>
/// The anchor still needs <see cref="PublicAttribute"/> or <see cref="GateAttribute"/> to say who
/// can see the value itself. A type may have at most one anchor.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class DelayAnchorAttribute : Attribute;
