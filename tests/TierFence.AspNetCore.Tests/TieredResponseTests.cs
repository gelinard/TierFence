using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TierFence.AspNetCore.Tests.Support;
using TierFence.Tests.Support;

namespace TierFence.AspNetCore.Tests;

public class TieredResponseTests
{
    [Theory]
    [InlineData("guest")]
    [InlineData("free")]
    [InlineData("standard")]
    [InlineData("premium")]
    public async Task Item_by_id_has_exactly_the_tier_paths(string tier)
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.GetAsync("/readings/r-old", tier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonPaths.Of(await Body(response)).ShouldBe(app.Policy.GetVisiblePaths(typeof(StationReading), app.Policy.GetTier(tier)));
    }

    [Theory]
    [InlineData("guest")]
    [InlineData("free")]
    [InlineData("standard")]
    [InlineData("premium")]
    public async Task List_items_have_exactly_the_tier_paths(string tier)
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.GetAsync("/readings", tier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var expected = app.Policy.GetVisiblePaths(typeof(StationReading), app.Policy.GetTier(tier)).Select(p => "$[*]" + p[1..]);
        JsonPaths.Of(await Body(response)).ShouldBe(expected);
    }

    [Fact]
    public async Task Gated_bool_is_absent_for_lower_tiers()
    {
        await using var app = await TestApp.StartAsync();

        var free = JsonNode.Parse(await Body(await app.GetAsync("/readings/r-old", "free")))!.AsObject();
        var standard = JsonNode.Parse(await Body(await app.GetAsync("/readings/r-old", "standard")))!.AsObject();

        free.ContainsKey("gustWarning").ShouldBeFalse();
        standard["gustWarning"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Theory]
    [InlineData(null, "humidity, wind")]
    [InlineData("free", "wind")]
    [InlineData("premium", null)]
    public async Task Withheld_header_lists_the_features_the_tier_lacks(string? caller, string? expected)
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.GetAsync("/readings/r-old", caller);

        var header = response.Headers.TryGetValues(TierFenceHeaders.Withheld, out var values) ? string.Join(",", values) : null;
        header.ShouldBe(expected);
    }

    [Fact]
    public async Task Wrapper_types_are_fenced_and_report_withheld_features()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.GetAsync("/page", "free");

        response.Headers.GetValues(TierFenceHeaders.Withheld).ShouldBe(["wind"]);
        var body = await Body(response);
        body.ShouldContain("\"humidity\":87");
        body.ShouldNotContain("windSpeed");
    }

    [Fact]
    public async Task Fenced_results_describe_their_response_type_for_openapi()
    {
        await using var app = await TestApp.StartAsync();

        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == "/page");

        endpoint.Metadata.OfType<IProducesResponseTypeMetadata>().ShouldContain(m => m.StatusCode == 200 && m.Type == typeof(ReadingPage));
    }

    private static Task<string> Body(HttpResponseMessage response) =>
        response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
}
