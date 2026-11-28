namespace TierFence;

/// <summary>Shows the property to every tier.</summary>
/// <remarks>On a positional record, write <c>[property: Public]</c>.</remarks>
[AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class PublicAttribute : Attribute;
