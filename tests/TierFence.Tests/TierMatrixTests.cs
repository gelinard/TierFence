using System.Text.Json;
using TierFence.Tests.Models;
using TierFence.Tests.Support;

namespace TierFence.Tests;

public class TierMatrixTests
{
    [Fact]
    public void Tiers_are_ranked_lowest_first()
    {
        var policy = Policies.Weather();

        policy.Tiers.ShouldBe([new Tier("guest", 0), new Tier("free", 1), new Tier("standard", 2), new Tier("premium", 3)]);
    }

    [Fact]
    public void Declared_feature_that_no_gate_uses_fails()
    {
        var ex = Should.Throw<TierFenceConfigurationException>(() => TierPolicy.Create(f => Policies
            .WeatherTiers(f)
            .Feature("air-quality").From("premium")
            .AddType<StationReading>()));

        ex.Errors.ShouldBe(["Feature \"air-quality\" is declared but no [Gate] uses it. Remove it, or gate a property with it."]);
    }

    [Fact]
    public void Feature_from_an_unknown_tier_fails()
    {
        var ex = Should.Throw<TierFenceConfigurationException>(() => TierPolicy.Create(f => f
            .Tiers("free", "standard")
            .Feature("wind").From("gold")
            .AddType<StationSummary>()));

        ex.Errors.ShouldBe(["Feature \"wind\" unlocks from \"gold\", which is not a declared tier. Tiers: free, standard."]);
    }

    [Fact]
    public void Duplicate_and_missing_declarations_fail_together()
    {
        var ex = Should.Throw<TierFenceConfigurationException>(() => TierPolicy.Create(f => f
            .Tiers("free", "free")
            .Feature("wind").From("free")
            .Feature("wind").From("free")));

        ex.Errors.ShouldBe([
            "Tier \"free\" is declared twice.",
            "Feature \"wind\" is declared twice.",
            "No [TierFenced] types are registered. Call AddTypesFrom(assembly) or AddType<T>().",
        ]);
    }

    [Fact]
    public void No_tiers_fails()
    {
        var ex = Should.Throw<TierFenceConfigurationException>(() => TierPolicy.Create(f => f.AddType<StationSummary>()));

        ex.Errors.ShouldContain("No tiers are declared. Call Tiers(\"lowest\", ..., \"highest\").");
    }

    [Fact]
    public void Public_is_reserved_as_a_feature_name()
    {
        var ex = Should.Throw<TierFenceConfigurationException>(() => TierPolicy.Create(f => f
            .Tiers("free")
            .Feature("public").From("free")
            .AddType<StationSummary>()));

        ex.Errors.ShouldContain("\"public\" cannot be a feature name. Use [Public] for properties every tier sees.");
    }

    [Fact]
    public void Tier_lookup_is_exact()
    {
        var policy = Policies.Weather();

        policy.TryGetTier("free", out var free).ShouldBeTrue();
        free.ShouldBe(new Tier("free", 1));
        policy.TryGetTier("Free", out _).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => policy.GetTier("gold"));
    }

    [Fact]
    public void Tiers_from_outside_the_policy_are_rejected()
    {
        var policy = Policies.Weather();

        Should.Throw<ArgumentException>(() => policy.GetSerializerOptions(new Tier("premium", 9)));
        Should.Throw<ArgumentException>(() => policy.GetSerializerOptions(new Tier("vip", 3)));
        Should.Throw<ArgumentException>(() => policy.GetSerializerOptions(default));
    }

    [Fact]
    public void Base_options_decide_the_json_names()
    {
        var snakeCase = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var policy = TierPolicy.Create(f => Policies.WeatherTiers(f).UseJsonOptions(snakeCase).AddType<StationReading>());

        policy.GetVisiblePaths(typeof(StationReading), policy.GetTier("standard")).ShouldContain("$.wind_gust");
        policy.ExportCatalogJson().ShouldContain("\"$.observed_at\"");
    }

    [Fact]
    public void Base_options_are_copied_not_frozen()
    {
        var options = new JsonSerializerOptions();

        TierPolicy.Create(f => Policies.WeatherTiers(f).UseJsonOptions(options).AddType<StationReading>());

        options.IsReadOnly.ShouldBeFalse();
    }

    [Fact]
    public void Tier_options_refuse_to_deserialize_fenced_types()
    {
        var policy = Policies.Weather();
        var options = policy.GetSerializerOptions(policy.GetTier("premium"));

        Should.Throw<InvalidOperationException>(() =>
            JsonSerializer.Deserialize<StationReading>("""{"stationId":"st-1","observedAt":null}""", options));
        Should.Throw<InvalidOperationException>(() =>
            JsonSerializer.Deserialize<StationSummary>("""{"stationId":"st-1","readingCount":1}""", policy.GetSerializerOptions(policy.GetTier("free"))));
    }
}
