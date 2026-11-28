using System.Text.Json.Serialization;

namespace TierFence.Cosmos.Tests.Support;

[TierFenced]
public sealed class StationReading
{
    [Public] public required string Id { get; init; }
    [Public] public required string StationId { get; init; }
    [Public, DelayAnchor] public DateTimeOffset? ObservedAt { get; init; }
    [Public] public double TemperatureC { get; init; }
    [Gate("humidity")] public double? Humidity { get; init; }
    [Gate("wind")] public double? WindSpeed { get; init; }
    [Gate("raw-sensor")] public SensorBreakdown? Sensors { get; init; }
}

public sealed class SensorBreakdown
{
    public double? BatteryVolts { get; init; }
    public IReadOnlyList<double> Samples { get; init; } = [];
}

/// <summary>JSON names that need quoting in a Cosmos query.</summary>
[TierFenced]
public sealed class OddNames
{
    [Public, JsonPropertyName("value")] public int Value { get; init; }
    [Gate("wind"), JsonPropertyName("wind \"speed\"")] public double WindSpeed { get; init; }
}

/// <summary>A required gated property can't be read back from a document that leaves it out.</summary>
[TierFenced]
public sealed class RequiredGate
{
    [Public] public required string Id { get; init; }
    [Gate("humidity")] public required double Humidity { get; init; }
}

/// <summary>The anchor is selected even for tiers that can't see it.</summary>
[TierFenced]
public sealed class GatedAnchor
{
    [Public] public required string Id { get; init; }
    [Gate("wind"), DelayAnchor] public DateTimeOffset? ObservedAt { get; init; }
}

[TierFenced]
public sealed record PositionalReading(
    [property: Public] string Id,
    [property: Gate("humidity")] double Humidity);

public sealed class Unfenced
{
    public string? Id { get; init; }
}
