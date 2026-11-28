using TierFence.Tests.Support;

namespace TierFence.Cosmos.Tests.Support;

internal static class Policies
{
    public static readonly DateTimeOffset Now = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    public static TierPolicy Weather(TimeProvider? clock = null, Action<TierFenceBuilder>? types = null) =>
        TierPolicy.Create(f =>
        {
            f.Tiers("guest", "free", "standard", "premium")
                .Feature("humidity").From("free")
                .Feature("wind").From("standard")
                .Feature("raw-sensor").From("premium")
                .Delay(TimeSpan.FromMinutes(60), "guest", "free")
                .AddType<StationReading>()
                .UseTimeProvider(clock ?? new ManualClock(Now));
            types?.Invoke(f);
        });
}
