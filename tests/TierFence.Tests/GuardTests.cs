using System.Text.Json;
using TierFence.Tests.Models;
using TierFence.Tests.Support;

namespace TierFence.Tests;

public class GuardTests
{
    [Fact]
    public void Protected_options_refuse_to_write_a_fenced_type()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        TierFenceGuard.Protect(options);

        var ex = Should.Throw<InvalidOperationException>(() => JsonSerializer.Serialize(Policies.FullReading(), options));

        ex.Message.ShouldStartWith("StationReading is [TierFenced] but is being serialized without TierFence");
    }

    [Fact]
    public void Protected_options_also_catch_fenced_types_inside_wrappers()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        TierFenceGuard.Protect(options);

        Should.Throw<InvalidOperationException>(() => JsonSerializer.Serialize(new { items = new[] { Policies.FullReading() } }, options));
    }

    [Fact]
    public void Protected_options_still_write_other_types()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        TierFenceGuard.Protect(options);

        JsonSerializer.Serialize(new SensorBreakdown { BatteryVolts = 3.7 }, options).ShouldStartWith("""{"batteryVolts":3.7""");
    }

    [Fact]
    public void Tier_options_built_from_protected_options_still_write()
    {
        var protectedOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        TierFenceGuard.Protect(protectedOptions);
        var policy = TierPolicy.Create(f => Policies.WeatherTiers(f).UseJsonOptions(protectedOptions).AddType<StationReading>());

        var json = JsonSerializer.Serialize(Policies.FullReading(), policy.GetSerializerOptions(policy.GetTier("premium")));

        json.ShouldContain("\"windGust\":11.8");
    }
}
