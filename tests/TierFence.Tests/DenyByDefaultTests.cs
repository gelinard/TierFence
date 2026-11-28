using TierFence.Tests.Models;
using TierFence.Tests.Models.Broken;
using TierFence.Tests.Support;

namespace TierFence.Tests;

public class DenyByDefaultTests
{
    [Fact]
    public void Unannotated_property_fails_startup_and_names_the_property()
    {
        var ex = Policies.FailsWith<ReadingWithUnannotatedGust>();

        ex.Errors.ShouldBe([
            "ReadingWithUnannotatedGust.WindGust: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it.",
        ]);
    }

    [Fact]
    public void Properties_that_are_never_written_need_no_attribute()
    {
        var policy = TierPolicy.Create(f => Policies.WeatherTiers(f).AddType<StationReading>().AddType<StationNote>());

        policy.GetVisiblePaths(typeof(StationNote), policy.GetTier("premium")).ShouldBe(["$.stationId"]);
    }

    [Fact]
    public void Property_with_both_gate_and_public_fails()
    {
        var ex = Policies.FailsWith<ReadingWithBothAnnotations>();

        ex.Errors.ShouldContain(e => e.StartsWith("ReadingWithBothAnnotations.WindSpeed: has both [Gate] and [Public]", StringComparison.Ordinal));
    }

    [Fact]
    public void Gate_with_an_undeclared_feature_fails()
    {
        var ex = Policies.FailsWith<ReadingWithUndeclaredFeature>();

        ex.Errors.ShouldContain(
            "ReadingWithUndeclaredFeature.VisibilityKm: [Gate(\"visibility\")] uses a feature that is not declared. Declared features: humidity, raw-sensor, wind.");
    }

    [Fact]
    public void Gate_with_an_empty_feature_name_fails()
    {
        var ex = Policies.FailsWith<ReadingWithEmptyGate>();

        ex.Errors.ShouldContain("ReadingWithEmptyGate.WindSpeed: [Gate] needs a feature name. Use one declared with Feature(...).");
    }

    [Fact]
    public void Type_added_without_TierFenced_fails()
    {
        var ex = Policies.FailsWith<ReadingWithoutTierFenced>();

        ex.Errors.ShouldContain("ReadingWithoutTierFenced: is added with AddType<T>() but is not [TierFenced].");
    }

    [Fact]
    public void Assembly_scan_reports_every_problem_at_once()
    {
        var ex = Should.Throw<TierFenceConfigurationException>(() =>
            TierPolicy.Create(f => Policies.WeatherTiers(f).AddTypesFrom(typeof(StationReading).Assembly)));

        ex.Errors.ShouldContain(e => e.StartsWith("ReadingWithUnannotatedGust.WindGust:", StringComparison.Ordinal));
        ex.Errors.ShouldContain(e => e.StartsWith("ReadingWithPublicDictionary $.extras:", StringComparison.Ordinal));
        ex.Errors.ShouldContain(e => e.StartsWith("ReadingWithTwoAnchors:", StringComparison.Ordinal));
        ex.Errors.ShouldContain(
            "ReadingWithoutTierFenced.WindSpeed: has TierFence attributes, but ReadingWithoutTierFenced is not [TierFenced], so nothing enforces them. Add [TierFenced] to the type.");
        ex.Message.ShouldStartWith($"TierFence configuration is invalid ({ex.Errors.Count} problems):");
    }

    [Fact]
    public void Valid_types_build_without_errors()
    {
        Should.NotThrow(() => Policies.Weather());
    }
}
