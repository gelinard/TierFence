namespace TierFence;

/// <summary>
/// Shows the property only to tiers that have <see cref="Feature"/>. Other tiers get JSON without
/// the property at all, not a null or default value.
/// </summary>
/// <remarks>
/// On a positional record, write <c>[property: Gate("...")]</c>. The attribute is valid on
/// properties only, so a bare <c>[Gate]</c> on a record parameter does not compile.
/// </remarks>
/// <param name="feature">The feature that unlocks the property, as declared with <c>Feature(...)</c>.</param>
[AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class GateAttribute(string feature) : Attribute
{
    /// <summary>The feature that unlocks the property.</summary>
    public string Feature { get; } = feature;
}
