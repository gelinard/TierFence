namespace TierFence.AspNetCore.Tests.Support;

[TierFenced]
public sealed class StationReading
{
    [Public] public required string Id { get; init; }

    [Public] public required string StationId { get; init; }

    [Public, DelayAnchor] public DateTimeOffset? ObservedAt { get; init; }

    [Public] public double TemperatureC { get; init; }

    [Gate("humidity")] public double? Humidity { get; init; }

    [Gate("wind")] public double? WindSpeed { get; init; }

    [Gate("wind")] public bool GustWarning { get; init; }
}

public sealed record ReadingPage(IReadOnlyList<StationReading> Items, string? NextCursor);

internal sealed class ReadingStore
{
    private readonly StationReading[] _readings =
    [
        Reading("r-old", TestApp.Now.AddHours(-3)),
        Reading("r-new", TestApp.Now.AddMinutes(-10)),
        Reading("r-unstamped", observedAt: null),
    ];

    public StationReading? Find(string id) => _readings.FirstOrDefault(r => r.Id == id);

    public IReadOnlyList<StationReading> List(DateTimeOffset? cutoff) =>
        [.. _readings.Where(r => cutoff is null || (r.ObservedAt is { } observed && observed <= cutoff))];

    private static StationReading Reading(string id, DateTimeOffset? observedAt) => new()
    {
        Id = id,
        StationId = "st-042",
        ObservedAt = observedAt,
        TemperatureC = 11.5,
        Humidity = 87,
        WindSpeed = 6.2,
        GustWarning = false,
    };
}
