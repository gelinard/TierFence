using System.Text.Json.Serialization;

namespace TierFence.Tests.Models;

[TierFenced]
public sealed class StationReading
{
    [Public] public required string StationId { get; init; }

    [Public, DelayAnchor] public required DateTimeOffset? ObservedAt { get; init; }

    [Public] public string? Conditions { get; init; }

    [Public] public double TemperatureC { get; init; }

    [Gate("humidity")] public double? Humidity { get; init; }

    [Gate("wind")] public double? WindSpeed { get; init; }

    [Gate("wind")] public double? WindGust { get; init; }

    [Gate("wind")] public int? WindDirection { get; init; }

    [Gate("wind")] public bool GustWarning { get; init; }

    [Gate("raw-sensor")] public SensorBreakdown? Sensors { get; init; }
}

// Not fenced: it is only reachable through the gated Sensors property, so the gate covers all of it.
public sealed class SensorBreakdown
{
    public double BatteryVolts { get; init; }

    public IReadOnlyList<ChannelSample> Channels { get; init; } = [];

    // A dictionary is fine here because the whole subtree sits behind a gate.
    public Dictionary<string, string> Firmware { get; init; } = [];
}

public sealed class ChannelSample
{
    public required string Channel { get; init; }

    public double Raw { get; init; }
}

[TierFenced]
public sealed record StationSummary(
    [property: Public] string StationId,
    [property: Public] int ReadingCount,
    [property: Gate("wind")] double? PeakGust);

[TierFenced]
public sealed class StationDay
{
    [Public] public required string StationId { get; init; }

    [Public] public DateOnly Day { get; init; }

    [Public] public IReadOnlyList<StationReading> Readings { get; init; } = [];
}

/// <summary>Properties the serializer never writes need no attribute.</summary>
[TierFenced]
public sealed class StationNote
{
    [Public] public required string StationId { get; init; }

    [JsonIgnore] public string? EditorComment { get; init; }

    public string? ReviewedBy { private get; init; }

    public string ImportToken { set => _ = value; }
}
