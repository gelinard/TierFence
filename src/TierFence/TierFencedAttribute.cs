namespace TierFence;

/// <summary>
/// Marks a type whose JSON output depends on the caller's tier. Every serialized property of the
/// type must carry either <see cref="GateAttribute"/> or <see cref="PublicAttribute"/>; anything
/// else fails at startup.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
public sealed class TierFencedAttribute : Attribute;
