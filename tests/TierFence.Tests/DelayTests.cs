using System.Text.Json;
using TierFence.Tests.Models;
using TierFence.Tests.Models.Broken;
using TierFence.Tests.Support;

namespace TierFence.Tests;

public class DelayTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);
    private readonly TierPolicy _policy = Policies.Weather(new ManualClock(Now));

    [Fact]
    public void Cutoff_is_now_minus_the_delay_for_delayed_tiers()
    {
        _policy.GetCutoff(_policy.GetTier("free")).ShouldBe(Now.AddMinutes(-60));
        _policy.GetCutoff(_policy.GetTier("standard")).ShouldBeNull();
    }

    [Fact]
    public void Cutoff_uses_the_clock_in_any_time_zone()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 3, 14, 14, 0, 0, TimeSpan.FromHours(2)));
        var policy = Policies.Weather(clock);

        policy.GetCutoff(policy.GetTier("guest")).ShouldBe(Now.AddMinutes(-60));
    }

    [Fact]
    public void Item_is_released_once_its_anchor_reaches_the_cutoff()
    {
        var free = _policy.GetTier("free");

        _policy.IsReleased(Now.AddMinutes(-60), free).ShouldBeTrue();
        _policy.IsReleased(Now.AddMinutes(-60).AddTicks(1), free).ShouldBeFalse();
    }

    [Fact]
    public void Missing_anchor_counts_as_not_released()
    {
        _policy.IsReleased(null, _policy.GetTier("guest")).ShouldBeFalse();
    }

    [Fact]
    public void Tiers_without_a_delay_see_everything()
    {
        var standard = _policy.GetTier("standard");

        _policy.IsReleased(Now, standard).ShouldBeTrue();
        _policy.IsReleased(null, standard).ShouldBeTrue();
    }

    [Fact]
    public void Item_check_reads_the_anchor_property()
    {
        var free = _policy.GetTier("free");

        _policy.IsItemReleased(Policies.FullReading(Now.AddHours(-2)), free).ShouldBeTrue();
        _policy.IsItemReleased(Policies.FullReading(Now.AddMinutes(-5)), free).ShouldBeFalse();
        _policy.IsItemReleased(new StationReading { StationId = "st-1", ObservedAt = null }, free).ShouldBeFalse();
        _policy.IsItemReleased(new StationSummary("st-1", 1, null), free).ShouldBeTrue();
    }

    [Fact]
    public void Tier_options_refuse_to_write_an_unreleased_item()
    {
        var options = _policy.GetSerializerOptions(_policy.GetTier("free"));

        var ex = Should.Throw<UnreleasedItemException>(() => JsonSerializer.Serialize(Policies.FullReading(Now.AddMinutes(-5)), options));

        ex.ItemType.ShouldBe(typeof(StationReading));
        ex.Tier.Name.ShouldBe("free");
        ex.Message.ShouldContain("GetCutoff");
    }

    [Fact]
    public void Tier_options_refuse_to_write_a_list_that_contains_an_unreleased_item()
    {
        var day = new StationDay
        {
            StationId = "st-042",
            Readings = [Policies.FullReading(Now.AddHours(-3)), Policies.FullReading(Now.AddMinutes(-1))],
        };

        Should.Throw<UnreleasedItemException>(() => JsonSerializer.Serialize(day, _policy.GetSerializerOptions(_policy.GetTier("guest"))));
        Should.NotThrow(() => JsonSerializer.Serialize(day, _policy.GetSerializerOptions(_policy.GetTier("standard"))));
    }

    [Fact]
    public void Anchor_must_be_a_DateTimeOffset()
    {
        Policies.FailsWith<ReadingWithStringAnchor>().Errors.ShouldContain(
            "ReadingWithStringAnchor.ObservedAt: [DelayAnchor] must be a DateTimeOffset or DateTimeOffset?, not String.");
    }

    [Fact]
    public void A_type_has_at_most_one_anchor()
    {
        Policies.FailsWith<ReadingWithTwoAnchors>().Errors.ShouldContain(
            "ReadingWithTwoAnchors: has 2 [DelayAnchor] properties. A type can have only one.");
    }

    [Fact]
    public void Delay_must_name_declared_tiers_and_be_positive()
    {
        var ex = Should.Throw<TierFenceConfigurationException>(() => TierPolicy.Create(f => f
            .Tiers("guest", "free")
            .Feature("wind").From("free")
            .Delay(TimeSpan.Zero, "guest")
            .Delay(TimeSpan.FromMinutes(5), "trial")
            .AddType<StationSummary>()));

        ex.Errors.ShouldContain("Delay 00:00:00 must be positive.");
        ex.Errors.ShouldContain("Delay names \"trial\", which is not a declared tier. Tiers: guest, free.");
    }
}
