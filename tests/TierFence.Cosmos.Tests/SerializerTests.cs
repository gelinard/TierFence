using System.Text.Json;
using Microsoft.Azure.Cosmos;
using TierFence.Cosmos.Tests.Support;

namespace TierFence.Cosmos.Tests;

public class SerializerTests
{
    private static readonly StationReading Reading = new()
    {
        Id = "r1",
        StationId = "st-1",
        ObservedAt = new DateTimeOffset(2026, 3, 14, 10, 30, 0, TimeSpan.FromHours(2)),
        TemperatureC = 11.5,
        Humidity = 87,
        WindSpeed = 6.2,
        Sensors = new SensorBreakdown { BatteryVolts = 3.7, Samples = [11.4, 11.6] },
    };

    [Fact]
    public void Documents_are_stored_in_full_with_fixed_width_utc_dates()
    {
        var json = CosmosJson(Policies.Weather());

        JsonSerializer.Serialize(Reading, json).ShouldBe(
            """{"id":"r1","stationId":"st-1","observedAt":"2026-03-14T08:30:00.0000000Z","temperatureC":11.5,"humidity":87,"windSpeed":6.2,"sensors":{"batteryVolts":3.7,"samples":[11.4,11.6]}}""");
    }

    [Fact]
    public void Any_iso_8601_date_can_be_read()
    {
        var json = CosmosJson(Policies.Weather());

        var reading = JsonSerializer.Deserialize<StationReading>("""{"id":"r1","stationId":"st-1","observedAt":"2026-03-14T10:30:00+02:00"}""", json)!;

        reading.ObservedAt.ShouldBe(new DateTimeOffset(2026, 3, 14, 8, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Protected_base_options_still_store_fenced_types()
    {
        var appJson = new JsonSerializerOptions(JsonSerializerOptions.Web);
        TierFenceGuard.Protect(appJson);
        var policy = Policies.Weather(types: f => f.UseJsonOptions(appJson));

        Should.Throw<InvalidOperationException>(() => JsonSerializer.Serialize(Reading, appJson));
        JsonSerializer.Serialize(Reading, CosmosJson(policy)).ShouldContain("\"sensors\"");
    }

    [Fact]
    public void Options_are_read_only()
    {
        CosmosJson(Policies.Weather()).IsReadOnly.ShouldBeTrue();
    }

    private static JsonSerializerOptions CosmosJson(TierPolicy policy) =>
        new CosmosClientOptions().UseTierFenceJson(policy).UseSystemTextJsonSerializerWithOptions;
}
