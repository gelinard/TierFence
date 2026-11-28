using TierFence.Tests.Models;

namespace TierFence.Tests.Support;

internal static class Policies
{
    public static TierPolicy Weather(TimeProvider? clock = null) =>
        TierPolicy.Create(f => WeatherTiers(f, clock)
            .AddType<StationReading>()
            .AddType<StationSummary>()
            .AddType<StationDay>());

    /// <summary>The weather tiers, features and delay, with no types registered.</summary>
    public static TierFenceBuilder WeatherTiers(TierFenceBuilder f, TimeProvider? clock = null) => f
        .Tiers("guest", "free", "standard", "premium")
        .Feature("humidity").From("free")
        .Feature("wind").From("standard")
        .Feature("raw-sensor").From("premium")
        .Delay(TimeSpan.FromMinutes(60), "guest", "free")
        .UseTimeProvider(clock ?? TimeProvider.System);

    /// <summary>
    /// Builds the weather tiers with <typeparamref name="T"/> next to the valid <see cref="StationReading"/>
    /// (which uses every feature, so only <typeparamref name="T"/>'s problems are reported) and returns the failure.
    /// </summary>
    public static TierFenceConfigurationException FailsWith<T>() =>
        Should.Throw<TierFenceConfigurationException>(() => TierPolicy.Create(f => WeatherTiers(f).AddType<StationReading>().AddType<T>()));

    public static StationReading FullReading(DateTimeOffset? observedAt = null) => new()
    {
        StationId = "st-042",
        ObservedAt = observedAt ?? new DateTimeOffset(2026, 3, 14, 9, 30, 0, TimeSpan.Zero),
        Conditions = "light rain",
        TemperatureC = 11.5,
        Humidity = 87,
        WindSpeed = 6.2,
        WindGust = 11.8,
        WindDirection = 240,
        GustWarning = false,
        Sensors = new SensorBreakdown
        {
            BatteryVolts = 3.71,
            Channels = [new ChannelSample { Channel = "t1", Raw = 2071 }],
        },
    };
}
