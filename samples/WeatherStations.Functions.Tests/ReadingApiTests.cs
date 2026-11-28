using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TierFence.Cosmos.Tests.Support;
using TierFence.Tests.Support;
using WeatherStations.Tests.Support;

namespace WeatherStations.Tests;

/// <summary>The sample's HTTP functions against the Cosmos DB emulator.</summary>
public class ReadingApiTests(CosmosEmulator emulator)
{
    private const string Station = "st-042";

    [Theory]
    [InlineData(null, "guest")]
    [InlineData("free", "free")]
    [InlineData("standard", "standard")]
    [InlineData("premium", "premium")]
    [InlineData("nobody", "guest")]
    public async Task Each_caller_gets_exactly_the_catalog_paths_of_their_tier(string? caller, string tier)
    {
        await using var app = await StartWithReadingsAsync();
        var expected = app.Policy.GetVisiblePaths(typeof(StationReading), app.Policy.GetTier(tier));

        var one = await app.CallAsync((f, r) => f.GetReading(r, Station, "r-earlier", default), caller);
        var list = await app.CallAsync((f, r) => f.ListReadings(r, Station, default), caller);

        JsonPaths.Of(one.Body).ShouldBe(expected);
        var items = Items(list);
        items.ShouldNotBeEmpty();
        items.ShouldAllBe(item => JsonPaths.Of(item.ToJsonString()).SequenceEqual(expected));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("free")]
    public async Task Delayed_tiers_never_get_a_reading_newer_than_an_hour(string? caller)
    {
        await using var app = await StartWithReadingsAsync();
        var cutoff = DateTimeOffset.UtcNow.AddHours(-1);

        var items = new List<JsonNode>();
        string? cursor = null;
        do
        {
            var page = await app.CallAsync((f, r) => f.ListReadings(r, Station, default), caller, query: Query(limit: 1, cursor));
            page.Status.ShouldBe(200);
            items.AddRange(Items(page));
            cursor = (string?)JsonNode.Parse(page.Body)!["nextCursor"];
        }
        while (cursor is not null);

        items.ShouldAllBe(item => item["observedAt"]!.GetValue<DateTimeOffset>() <= cutoff);
        items.Select(item => (string?)item["id"]).ShouldBe(["r-earlier"]);
    }

    [Theory]
    [InlineData(null, 404)]
    [InlineData("free", 404)]
    [InlineData("standard", 200)]
    public async Task Fresh_reading_by_id_is_hidden_until_it_is_released(string? caller, int status)
    {
        await using var app = await StartWithReadingsAsync();

        var response = await app.CallAsync((f, r) => f.GetReading(r, Station, "r-now", default), caller);

        response.Status.ShouldBe(status);
    }

    [Fact]
    public async Task Withheld_header_names_what_an_upgrade_would_add()
    {
        await using var app = await StartWithReadingsAsync();

        var guest = await app.CallAsync((f, r) => f.ListReadings(r, Station, default));
        var premium = await app.CallAsync((f, r) => f.ListReadings(r, Station, default), "premium");

        guest.Headers["TierFence-Withheld"].ToString().ShouldBe("humidity, wind, raw-sensor");
        premium.Headers.ContainsKey("TierFence-Withheld").ShouldBeFalse();
    }

    [Fact]
    public async Task Signed_in_caller_without_a_subscription_is_logged()
    {
        await using var app = await StartWithReadingsAsync();

        await app.CallAsync((f, r) => f.ListReadings(r, Station, default), "nobody");

        app.Logs.ShouldContain(l => l.Level == LogLevel.Warning && l.Message.Contains("has no tier record"));
    }

    [Fact]
    public async Task Creating_a_reading_twice_is_a_conflict()
    {
        await using var app = await StartWithReadingsAsync();

        var response = await CreateAsync(app, "r-earlier", TimeSpan.FromHours(-2));

        response.Status.ShouldBe(409);
    }

    [Fact]
    public async Task Changing_a_reading_needs_its_current_etag()
    {
        await using var app = await StartWithReadingsAsync();
        var created = await CreateAsync(app, "r-fix", TimeSpan.FromHours(-3));
        var first = created.Headers.ETag.ToString();
        var change = Input("r-fix", TimeSpan.FromHours(-3)) with { Conditions = "fog" };

        var replaced = await app.CallAsync((f, r) => f.ReplaceReading(r, Station, "r-fix", default), json: change, ifMatch: first);
        var stale = await app.CallAsync((f, r) => f.ReplaceReading(r, Station, "r-fix", default), json: change, ifMatch: first);
        var current = await app.CallAsync((f, r) => f.ReplaceReading(r, Station, "r-fix", default), json: change, ifMatch: replaced.Headers.ETag.ToString());

        created.Status.ShouldBe(201);
        replaced.Status.ShouldBe(204);
        replaced.Headers.ETag.ToString().ShouldNotBe(first);
        stale.Status.ShouldBe(412);
        current.Status.ShouldBe(204);
    }

    [Fact]
    public async Task Changing_a_reading_without_an_etag_is_refused()
    {
        await using var app = await StartWithReadingsAsync();

        var response = await app.CallAsync((f, r) => f.ReplaceReading(r, Station, "r-earlier", default), json: Input("r-earlier", TimeSpan.FromHours(-2)));

        response.Status.ShouldBe(428);
    }

    [Fact]
    public async Task Reads_carry_no_etag()
    {
        // An ETag changes when hidden fields change, which would tell lower tiers something.
        await using var app = await StartWithReadingsAsync();

        var response = await app.CallAsync((f, r) => f.GetReading(r, Station, "r-earlier", default), "premium");

        response.Status.ShouldBe(200);
        response.Headers.ContainsKey("ETag").ShouldBeFalse();
    }

    [Fact]
    public async Task Invalid_reading_is_rejected_with_every_problem()
    {
        await using var app = await StartWithReadingsAsync();

        var response = await app.CallAsync((f, r) => f.CreateReading(r, Station, default), json: new { id = "a/b" });

        response.Status.ShouldBe(400);
        JsonNode.Parse(response.Body)!["errors"]!.AsObject().Select(e => e.Key)
            .ShouldBe(["id", "observedAt", "conditions", "temperatureC"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=101")]
    [InlineData("?limit=many")]
    [InlineData("?cursor=bm90IGEgY3Vyc29y")]
    [InlineData("?cursor=%%%")]
    public async Task Bad_paging_input_is_a_bad_request(string query)
    {
        await using var app = await StartWithReadingsAsync();

        var response = await app.CallAsync((f, r) => f.ListReadings(r, Station, default), query: query);

        response.Status.ShouldBe(400);
    }

    /// <summary>r-earlier was observed two hours ago, r-now five minutes ago.</summary>
    private async Task<SampleApp> StartWithReadingsAsync()
    {
        var app = await SampleApp.StartAsync(emulator);
        (await CreateAsync(app, "r-earlier", TimeSpan.FromHours(-2))).Status.ShouldBe(201);
        (await CreateAsync(app, "r-now", TimeSpan.FromMinutes(-5))).Status.ShouldBe(201);
        return app;
    }

    private static Task<Response> CreateAsync(SampleApp app, string id, TimeSpan age) =>
        app.CallAsync((f, r) => f.CreateReading(r, Station, default), json: Input(id, age));

    private static ReadingBody Input(string id, TimeSpan age) => new(
        id,
        DateTimeOffset.UtcNow + age,
        "light rain",
        TemperatureC: 9.8,
        Humidity: 91,
        WindSpeed: 7.4,
        WindGust: 12.9,
        WindDirection: 250,
        new SensorBreakdown { BatteryVolts = 3.71, SignalDbm = -67, TemperatureSamplesC = [9.7, 9.8, 9.9] });

    private static List<JsonNode> Items(Response response) =>
        [.. JsonNode.Parse(response.Body)!["items"]!.AsArray().Select(item => item!)];

    private static string Query(int limit, string? cursor) =>
        cursor is null ? $"?limit={limit}" : $"?limit={limit}&cursor={Uri.EscapeDataString(cursor)}";

    private sealed record ReadingBody(
        string Id,
        DateTimeOffset ObservedAt,
        string Conditions,
        double TemperatureC,
        double Humidity,
        double WindSpeed,
        double WindGust,
        int WindDirection,
        SensorBreakdown Sensors);
}
