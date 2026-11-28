using TierFence;

namespace WeatherStations;

/// <summary>A reading as callers see it, and as it is stored. Every property says who may see it.</summary>
[TierFenced]
public sealed class StationReading
{
    [Public] public required string Id { get; init; }
    [Public] public required string StationId { get; init; }
    [Public, DelayAnchor] public required DateTimeOffset ObservedAt { get; init; }
    [Public] public required string Conditions { get; init; }
    [Public] public double TemperatureC { get; init; }
    [Gate("humidity")] public double? Humidity { get; init; }
    [Gate("wind")] public double? WindSpeed { get; init; }
    [Gate("wind")] public double? WindGust { get; init; }
    [Gate("wind")] public int? WindDirection { get; init; }
    [Gate("raw-sensor")] public SensorBreakdown? Sensors { get; init; }
}

/// <summary>Raw values from the station. Its gate covers the whole object.</summary>
public sealed class SensorBreakdown
{
    public double? BatteryVolts { get; init; }
    public int? SignalDbm { get; init; }
    public IReadOnlyList<double> TemperatureSamplesC { get; init; } = [];
}
