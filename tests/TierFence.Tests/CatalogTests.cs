using System.Security.Cryptography;
using System.Text;
using TierFence.Tests.Models;
using TierFence.Tests.Support;

namespace TierFence.Tests;

public class CatalogTests
{
    [Fact]
    public void Catalog_matches_the_approved_snapshot()
    {
        Snapshot.Match(Policies.Weather().ExportCatalogJson(), "weather-catalog");
    }

    [Fact]
    public void Fingerprint_is_the_sha256_of_the_approved_catalog()
    {
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Snapshot.ReadApproved("weather-catalog"))));

        Policies.Weather().Fingerprint.ShouldBe(expected);
    }

    [Fact]
    public void Fingerprint_is_the_same_for_the_same_setup()
    {
        Policies.Weather().Fingerprint.ShouldBe(Policies.Weather().Fingerprint);
    }

    [Fact]
    public void Fingerprint_changes_when_an_entitlement_changes()
    {
        var moved = TierPolicy.Create(f => f
            .Tiers("guest", "free", "standard", "premium")
            .Feature("humidity").From("free")
            .Feature("wind").From("premium")
            .Feature("raw-sensor").From("premium")
            .Delay(TimeSpan.FromMinutes(60), "guest", "free")
            .AddType<StationReading>()
            .AddType<StationSummary>()
            .AddType<StationDay>());

        moved.Fingerprint.ShouldNotBe(Policies.Weather().Fingerprint);
    }

    [Fact]
    public void Withheld_features_list_what_an_upgrade_would_add()
    {
        var policy = Policies.Weather();

        policy.GetWithheldFeatures(typeof(StationReading), policy.GetTier("guest")).ShouldBe(["humidity", "wind", "raw-sensor"]);
        policy.GetWithheldFeatures(typeof(StationReading), policy.GetTier("standard")).ShouldBe(["raw-sensor"]);
        policy.GetWithheldFeatures(typeof(StationSummary), policy.GetTier("standard")).ShouldBeEmpty();
    }

    [Fact]
    public void Withheld_features_look_through_wrappers_and_collections()
    {
        var policy = Policies.Weather();
        var free = policy.GetTier("free");

        policy.GetWithheldFeatures(typeof(List<StationReading>), free).ShouldBe(["wind", "raw-sensor"]);
        policy.GetWithheldFeatures(typeof(Dictionary<string, StationSummary>), free).ShouldBe(["wind"]);
        policy.GetWithheldFeatures(typeof(SensorBreakdown), free).ShouldBeEmpty();
    }

    [Fact]
    public void Visible_paths_are_only_listed_for_registered_types()
    {
        var policy = Policies.Weather();

        Should.Throw<ArgumentException>(() => policy.GetVisiblePaths(typeof(SensorBreakdown), policy.GetTier("free")));
    }
}
