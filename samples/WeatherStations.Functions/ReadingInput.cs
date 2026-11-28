namespace WeatherStations;

/// <summary>
/// What a station sends. Requests use their own type: TierFence's response options never read
/// requests, and this way a client can't set fields it shouldn't.
/// </summary>
public sealed class ReadingInput
{
    public string? Id { get; init; }
    public DateTimeOffset? ObservedAt { get; init; }
    public string? Conditions { get; init; }
    public double? TemperatureC { get; init; }
    public double? Humidity { get; init; }
    public double? WindSpeed { get; init; }
    public double? WindGust { get; init; }
    public int? WindDirection { get; init; }
    public SensorBreakdown? Sensors { get; init; }

    public Dictionary<string, string[]> Validate(bool requireId)
    {
        var errors = new Dictionary<string, string[]>();

        if (requireId && string.IsNullOrWhiteSpace(Id))
            errors["id"] = ["Required."];
        else if (Id is not null && (Id.Length > 255 || Id.IndexOfAny(['/', '\\', '?', '#']) >= 0))
            errors["id"] = ["At most 255 characters, without / \\ ? or #."];

        if (ObservedAt is null)
            errors["observedAt"] = ["Required."];
        if (string.IsNullOrWhiteSpace(Conditions))
            errors["conditions"] = ["Required."];
        if (TemperatureC is null)
            errors["temperatureC"] = ["Required."];

        return errors;
    }

    /// <summary>Call after <see cref="Validate"/> found no errors.</summary>
    public StationReading ToReading(string stationId, string id) => new()
    {
        Id = id,
        StationId = stationId,
        ObservedAt = ObservedAt!.Value,
        Conditions = Conditions!,
        TemperatureC = TemperatureC!.Value,
        Humidity = Humidity,
        WindSpeed = WindSpeed,
        WindGust = WindGust,
        WindDirection = WindDirection,
        Sensors = Sensors,
    };
}
