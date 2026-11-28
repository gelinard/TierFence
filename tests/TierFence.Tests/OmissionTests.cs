using System.Text.Json;
using System.Text.Json.Nodes;
using TierFence.Tests.Models;
using TierFence.Tests.Support;

namespace TierFence.Tests;

public class OmissionTests
{
    private readonly TierPolicy _policy = Policies.Weather();

    [Fact]
    public void Gated_bool_is_left_out_not_written_as_false()
    {
        var reading = Policies.FullReading();

        var free = Write(reading, "free");
        var standard = Write(reading, "standard");

        free.ContainsKey("gustWarning").ShouldBeFalse();
        standard["gustWarning"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public void Gated_nested_object_is_left_out_with_its_whole_subtree()
    {
        var reading = Policies.FullReading();

        Write(reading, "standard").ContainsKey("sensors").ShouldBeFalse();
        Write(reading, "premium")["sensors"]!["channels"]![0]!["raw"]!.GetValue<double>().ShouldBe(2071);
    }

    [Fact]
    public void Gates_apply_to_fenced_items_inside_lists()
    {
        var day = new StationDay
        {
            StationId = "st-042",
            Day = new DateOnly(2026, 3, 14),
            Readings = [Policies.FullReading(), Policies.FullReading()],
        };

        var json = JsonSerializer.Serialize(day, _policy.GetSerializerOptions(_policy.GetTier("free")));

        JsonPaths.Of(json).ShouldBe(_policy.GetVisiblePaths(typeof(StationDay), _policy.GetTier("free")));
        json.ShouldNotContain("windSpeed");
        json.ShouldContain("\"humidity\":87");
    }

    [Theory]
    [InlineData("guest")]
    [InlineData("free")]
    [InlineData("standard")]
    [InlineData("premium")]
    public void Each_tier_sees_exactly_the_paths_listed_in_the_catalog(string tierName)
    {
        var tier = _policy.GetTier(tierName);

        var json = JsonSerializer.Serialize(Policies.FullReading(), _policy.GetSerializerOptions(tier));

        JsonPaths.Of(json).ShouldBe(_policy.GetVisiblePaths(typeof(StationReading), tier));
    }

    [Fact]
    public void Positional_record_serializes_with_its_gated_parameter_left_out()
    {
        var summary = new StationSummary("st-042", ReadingCount: 96, PeakGust: 14.1);

        var free = JsonSerializer.Serialize(summary, _policy.GetSerializerOptions(_policy.GetTier("free")));
        var standard = JsonSerializer.Serialize(summary, _policy.GetSerializerOptions(_policy.GetTier("standard")));

        free.ShouldBe("""{"stationId":"st-042","readingCount":96}""");
        standard.ShouldBe("""{"stationId":"st-042","readingCount":96,"peakGust":14.1}""");
    }

    [Fact]
    public void Unfenced_types_are_written_normally()
    {
        var options = _policy.GetSerializerOptions(_policy.GetTier("guest"));

        JsonSerializer.Serialize(new { Name = "anything" }, options).ShouldBe("""{"name":"anything"}""");
    }

    private JsonObject Write(StationReading reading, string tier) =>
        JsonNode.Parse(JsonSerializer.Serialize(reading, _policy.GetSerializerOptions(_policy.GetTier(tier))))!.AsObject();
}
