using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TierFence.AspNetCore.Tests.Support;

namespace TierFence.AspNetCore.Tests;

public class DelayCheckTests
{
    [Fact]
    public async Task Unreleased_item_by_id_is_not_found_for_delayed_tiers()
    {
        await using var app = await TestApp.StartAsync();

        (await app.GetAsync("/readings/r-new", "free")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await app.GetAsync("/readings/r-new", "standard")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Item_without_a_release_time_is_not_found_for_delayed_tiers()
    {
        await using var app = await TestApp.StartAsync();

        (await app.GetAsync("/readings/r-unstamped")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_that_leaks_an_unreleased_item_fails_with_500_and_logs_an_error()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.GetAsync("/readings/unfiltered", "free");

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
        var error = app.Logs.Where(l => l.Level >= LogLevel.Warning).ShouldHaveSingleItem();
        error.Level.ShouldBe(LogLevel.Error);
        error.Message.ShouldContain("missing the delay filter");
        error.Exception.ShouldBeOfType<UnreleasedItemException>();
    }

    [Fact]
    public async Task Filtered_list_returns_only_released_items()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.GetAsync("/readings", "free");

        await Ids(response).ShouldBe(["r-old"]);
    }

    [Fact]
    public async Task Tiers_without_a_delay_see_every_item()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.GetAsync("/readings/unfiltered", "premium");

        await Ids(response).ShouldBe(["r-old", "r-new", "r-unstamped"]);
    }

    private static async Task<string[]> Ids(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var items = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsArray();
        return [.. items.Select(i => i!["id"]!.GetValue<string>())];
    }
}

internal static class TaskShouldExtensions
{
    public static async Task ShouldBe(this Task<string[]> actual, string[] expected) => (await actual).ShouldBe(expected);
}
