using System.Buffers.Text;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using TierFence.Cosmos.Tests.Support;

namespace TierFence.Cosmos.Tests;

/// <summary>Runs the generated queries against the Cosmos DB emulator.</summary>
public class EmulatorTests(CosmosEmulator emulator) : IDisposable
{
    private static readonly PartitionKey Station = new("st-1");

    private readonly TierPolicy _policy = Policies.Weather();
    private CosmosClient? _client;

    public void Dispose()
    {
        _client?.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData("guest", "id, stationId, observedAt, temperatureC")]
    [InlineData("free", "id, stationId, observedAt, temperatureC, humidity")]
    [InlineData("standard", "id, stationId, observedAt, temperatureC, humidity, windSpeed")]
    [InlineData("premium", "id, stationId, observedAt, temperatureC, humidity, windSpeed, sensors")]
    public async Task Each_tier_loads_only_the_fields_it_can_see(string tierName, string fields)
    {
        var container = await SeedAsync();
        var query = _policy.CreateCosmosQuery<StationReading>(_policy.GetTier(tierName));

        var page = await container.ReadPageAsync<JsonElement>(query, cursor: null, pageSize: 100, Station, TestContext.Current.CancellationToken);

        page.Items.ShouldNotBeEmpty();
        page.Items.ShouldAllBe(item => string.Join(", ", item.EnumerateObject().Select(p => p.Name)) == fields);
    }

    [Theory]
    [InlineData("guest")]
    [InlineData("free")]
    public async Task Delayed_tiers_get_only_released_items_on_every_page(string tierName)
    {
        var container = await SeedAsync();
        var tier = _policy.GetTier(tierName);
        var cutoff = _policy.GetCutoff(tier)!.Value;
        var query = _policy.CreateCosmosQuery<StationReading>(tier, where: "c.stationId = @stationId")
            .WithParameter("@stationId", "st-1");

        var pages = await ReadAllPagesAsync(container, query, pageSize: 3);

        pages.Count.ShouldBeGreaterThan(1);
        pages.ShouldAllBe(page => page.Count <= 3);
        var items = pages.SelectMany(p => p).ToList();
        items.ShouldAllBe(r => r.ObservedAt <= cutoff);
        items.Select(r => r.Id).Order().ShouldBe(["r04", "r05", "r06", "r07", "r08", "r09", "r10", "r11"]);
    }

    [Fact]
    public async Task Tier_without_a_delay_gets_every_item_including_unstamped_ones()
    {
        var container = await SeedAsync();
        var query = _policy.CreateCosmosQuery<StationReading>(_policy.GetTier("premium"), where: "c.stationId = @stationId")
            .WithParameter("@stationId", "st-1");

        var items = (await ReadAllPagesAsync(container, query, pageSize: 5)).SelectMany(p => p).ToList();

        items.Count.ShouldBe(13);
        items.ShouldContain(r => r.Id == "r-unstamped");
    }

    [Fact]
    public async Task Loaded_items_serialize_for_the_tier()
    {
        var container = await SeedAsync();
        var free = _policy.GetTier("free");
        var query = _policy.CreateCosmosQuery<StationReading>(free);

        var page = await container.ReadPageAsync<StationReading>(query, cursor: null, pageSize: 100, Station, TestContext.Current.CancellationToken);

        var json = JsonSerializer.Serialize(page, _policy.GetSerializerOptions(free));
        json.ShouldContain("\"humidity\":");
        json.ShouldNotContain("windSpeed");
    }

    [Fact]
    public async Task Dates_are_stored_as_fixed_width_utc()
    {
        var container = await SeedAsync();

        using var response = await container.ReadItemStreamAsync("r00", Station, cancellationToken: TestContext.Current.CancellationToken);
        using var document = await JsonDocument.ParseAsync(response.Content, cancellationToken: TestContext.Current.CancellationToken);

        document.RootElement.GetProperty("observedAt").GetString().ShouldBe("2026-03-14T12:00:00.0000000Z");
    }

    [Fact]
    public async Task Cursor_that_cosmos_rejects_is_an_argument_error()
    {
        var container = await SeedAsync();
        var query = _policy.CreateCosmosQuery<StationReading>(_policy.GetTier("premium"));
        var forged = Base64Url.EncodeToString(Encoding.UTF8.GetBytes("not a continuation token"));

        var ex = await Should.ThrowAsync<ArgumentException>(() =>
            container.ReadPageAsync<StationReading>(query, forged, pageSize: 5, Station, TestContext.Current.CancellationToken));

        ex.ParamName.ShouldBe("cursor");
        ex.InnerException.ShouldBeOfType<CosmosException>().StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Readings r00 (now) to r11 (2h45m ago) every 15 minutes, one without a time, and one on
    /// another station. With a 60-minute delay, r04 to r11 are released.
    /// </summary>
    private async Task<Container> SeedAsync()
    {
        _client = emulator.CreateClient(new CosmosClientOptions().UseTierFenceJson(_policy));
        var container = await CosmosEmulator.CreateContainerAsync(_client);

        var readings = Enumerable.Range(0, 12)
            .Select(i => Reading($"r{i:00}", "st-1", Policies.Now.AddMinutes(-15 * i)))
            .Append(Reading("r-unstamped", "st-1", observedAt: null))
            .Append(Reading("x-other", "st-2", Policies.Now.AddHours(-3)));

        foreach (var reading in readings)
            await container.CreateItemAsync(reading, new PartitionKey(reading.StationId), cancellationToken: TestContext.Current.CancellationToken);

        return container;
    }

    private static StationReading Reading(string id, string stationId, DateTimeOffset? observedAt) => new()
    {
        Id = id,
        StationId = stationId,
        ObservedAt = observedAt,
        TemperatureC = 11.5,
        Humidity = 87,
        WindSpeed = 6.2,
        Sensors = new SensorBreakdown { BatteryVolts = 3.7, Samples = [11.4] },
    };

    private static async Task<List<IReadOnlyList<StationReading>>> ReadAllPagesAsync(Container container, QueryDefinition query, int pageSize)
    {
        var pages = new List<IReadOnlyList<StationReading>>();
        string? cursor = null;
        do
        {
            var page = await container.ReadPageAsync<StationReading>(query, cursor, pageSize, Station, TestContext.Current.CancellationToken);
            pages.Add(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return pages;
    }
}
