using System.Text.Json;
using TierFence.Cosmos.Tests.Support;
using TierFence.Tests.Support;

namespace TierFence.Cosmos.Tests;

public class QueryTests
{
    [Fact]
    public void Delayed_tier_selects_its_fields_and_filters_on_the_cutoff()
    {
        var policy = Policies.Weather();

        var query = policy.CreateCosmosQuery<StationReading>(policy.GetTier("guest"));

        query.QueryText.ShouldBe(
            """SELECT VALUE {"id": c["id"], "stationId": c["stationId"], "observedAt": c["observedAt"], "temperatureC": c["temperatureC"]} FROM c WHERE c["observedAt"] <= @tierFenceCutoff""");
        query.GetQueryParameters().ShouldHaveSingleItem().ShouldBe(("@tierFenceCutoff", (object)"2026-03-14T11:00:00.0000000Z"));
    }

    [Fact]
    public void Each_tier_selects_the_fields_it_can_see()
    {
        var policy = Policies.Weather();

        policy.CreateCosmosQuery<StationReading>(policy.GetTier("free")).QueryText
            .ShouldStartWith("""SELECT VALUE {"id": c["id"], "stationId": c["stationId"], "observedAt": c["observedAt"], "temperatureC": c["temperatureC"], "humidity": c["humidity"]} FROM c""");
        policy.CreateCosmosQuery<StationReading>(policy.GetTier("standard")).QueryText
            .ShouldBe("""SELECT VALUE {"id": c["id"], "stationId": c["stationId"], "observedAt": c["observedAt"], "temperatureC": c["temperatureC"], "humidity": c["humidity"], "windSpeed": c["windSpeed"]} FROM c""");
    }

    [Fact]
    public void Tier_without_a_delay_has_no_cutoff()
    {
        var policy = Policies.Weather();

        var query = policy.CreateCosmosQuery<StationReading>(policy.GetTier("premium"));

        query.QueryText.ShouldBe(
            """SELECT VALUE {"id": c["id"], "stationId": c["stationId"], "observedAt": c["observedAt"], "temperatureC": c["temperatureC"], "humidity": c["humidity"], "windSpeed": c["windSpeed"], "sensors": c["sensors"]} FROM c""");
        query.GetQueryParameters().ShouldBeEmpty();
    }

    [Fact]
    public void Your_condition_is_kept_whole_next_to_the_cutoff()
    {
        var policy = Policies.Weather();

        var query = policy.CreateCosmosQuery<StationReading>(
                policy.GetTier("free"),
                where: "c.stationId = @a OR c.stationId = @b",
                orderBy: "c.observedAt DESC")
            .WithParameter("@a", "st-1")
            .WithParameter("@b", "st-2");

        query.QueryText.ShouldEndWith(
            """ FROM c WHERE c["observedAt"] <= @tierFenceCutoff AND (c.stationId = @a OR c.stationId = @b) ORDER BY c.observedAt DESC""");
        query.GetQueryParameters().Select(p => p.Name).ShouldBe(["@tierFenceCutoff", "@a", "@b"]);
    }

    [Fact]
    public void Cutoff_is_written_as_fixed_width_utc()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 3, 14, 13, 30, 15, TimeSpan.FromHours(2)).AddTicks(1234));
        var policy = Policies.Weather(clock);

        var query = policy.CreateCosmosQuery<StationReading>(policy.GetTier("guest"));

        query.GetQueryParameters().ShouldHaveSingleItem().Value.ShouldBe("2026-03-14T10:30:15.0001234Z");
    }

    [Fact]
    public void Delay_anchor_is_selected_even_when_the_tier_cannot_see_it()
    {
        // The serializer reads the anchor to check the item is released, then leaves it out.
        var policy = Policies.Weather(types: f => f.AddType<GatedAnchor>());

        var query = policy.CreateCosmosQuery<GatedAnchor>(policy.GetTier("guest"));

        query.QueryText.ShouldBe("""SELECT VALUE {"id": c["id"], "observedAt": c["observedAt"]} FROM c WHERE c["observedAt"] <= @tierFenceCutoff""");
    }

    [Fact]
    public void Json_names_are_quoted()
    {
        var policy = Policies.Weather(types: f => f.AddType<OddNames>());

        var query = policy.CreateCosmosQuery<OddNames>(policy.GetTier("standard"));

        query.QueryText.ShouldBe("""SELECT VALUE {"value": c["value"], "wind \"speed\"": c["wind \"speed\""]} FROM c""");
    }

    [Fact]
    public void Names_follow_the_policy_json_settings()
    {
        var json = new JsonSerializerOptions(JsonSerializerOptions.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var policy = Policies.Weather(types: f => f.UseJsonOptions(json));

        var query = policy.CreateCosmosQuery<StationReading>(policy.GetTier("guest"));

        query.QueryText.ShouldBe(
            """SELECT VALUE {"id": c["id"], "station_id": c["station_id"], "observed_at": c["observed_at"], "temperature_c": c["temperature_c"]} FROM c WHERE c["observed_at"] <= @tierFenceCutoff""");
    }

    [Fact]
    public void Required_gated_property_is_rejected()
    {
        var policy = Policies.Weather(types: f => f.AddType<RequiredGate>());

        var ex = Should.Throw<TierFenceConfigurationException>(() => policy.CreateCosmosQuery<RequiredGate>(policy.GetTier("premium")));

        ex.Errors.ShouldHaveSingleItem().ShouldStartWith("RequiredGate.Humidity: is required, but a tier that can't see it gets documents without it");
    }

    [Fact]
    public void Positional_record_works_with_default_json_settings()
    {
        var policy = Policies.Weather(types: f => f.AddType<PositionalReading>());

        policy.CreateCosmosQuery<PositionalReading>(policy.GetTier("guest")).QueryText
            .ShouldBe("""SELECT VALUE {"id": c["id"]} FROM c""");
    }

    [Fact]
    public void Positional_record_is_rejected_when_constructor_parameters_are_required()
    {
        var json = new JsonSerializerOptions(JsonSerializerOptions.Web) { RespectRequiredConstructorParameters = true };
        var policy = Policies.Weather(types: f => f.AddType<PositionalReading>().UseJsonOptions(json));

        var ex = Should.Throw<TierFenceConfigurationException>(() => policy.CreateCosmosQuery<PositionalReading>(policy.GetTier("guest")));

        ex.Errors.ShouldHaveSingleItem().ShouldStartWith("PositionalReading.Humidity: is required");
    }

    [Fact]
    public void Unregistered_type_is_rejected()
    {
        var policy = Policies.Weather();

        var ex = Should.Throw<ArgumentException>(() => policy.CreateCosmosQuery<Unfenced>(policy.GetTier("guest")));

        ex.Message.ShouldStartWith("Unfenced is not a registered [TierFenced] type.");
    }

    [Fact]
    public void Tier_from_another_policy_is_rejected()
    {
        var policy = Policies.Weather();
        var other = TierPolicy.Create(f => f.Tiers("bronze", "silver").Feature("wind").From("silver").AddType<OddNames>());

        Should.Throw<ArgumentException>(() => policy.CreateCosmosQuery<StationReading>(other.GetTier("silver")));
    }
}
