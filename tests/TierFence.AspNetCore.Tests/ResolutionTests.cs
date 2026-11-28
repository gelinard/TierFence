using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging;
using TierFence.AspNetCore.Tests.Support;
using TierFence.Tests.Support;

namespace TierFence.AspNetCore.Tests;

public class ResolutionTests
{
    [Fact]
    public async Task Anonymous_callers_get_the_lowest_tier()
    {
        await using var app = await TestApp.StartAsync();
        using var resolutions = Collect(app);

        var response = await app.GetAsync("/readings/r-old");

        JsonPaths.Of(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .ShouldBe(app.Policy.GetVisiblePaths(typeof(StationReading), app.Policy.GetTier("guest")));
        ShouldHaveTags(resolutions.GetMeasurementSnapshot().ShouldHaveSingleItem(), "guest", "anonymous");
    }

    [Fact]
    public async Task Unknown_user_gets_the_lowest_tier_a_warning_and_a_metric()
    {
        await using var app = await TestApp.StartAsync();
        using var resolutions = Collect(app);

        var response = await app.GetAsync("/readings/r-old", "nobody");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ShouldHaveTags(resolutions.GetMeasurementSnapshot().ShouldHaveSingleItem(), "guest", "unknown_user");
        var warning = app.Logs.Where(l => l.Level >= LogLevel.Warning).ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain("has no tier record");
    }

    [Fact]
    public async Task Resolved_callers_are_counted_by_tier()
    {
        await using var app = await TestApp.StartAsync();
        using var resolutions = Collect(app);

        await app.GetAsync("/readings/r-old", "standard");

        ShouldHaveTags(resolutions.GetMeasurementSnapshot().ShouldHaveSingleItem(), "standard", "resolved");
    }

    [Fact]
    public async Task Tier_is_resolved_once_per_request()
    {
        await using var app = await TestApp.StartAsync();
        using var resolutions = Collect(app);

        // The list endpoint asks for the tier itself, then the fenced result asks again.
        await app.GetAsync("/readings", "free");

        resolutions.GetMeasurementSnapshot().Count.ShouldBe(1);
    }

    [Fact]
    public async Task Failed_lookup_fails_the_request_instead_of_downgrading()
    {
        await using var app = await TestApp.StartAsync();

        var ex = await Should.ThrowAsync<InvalidOperationException>(() => app.GetAsync("/readings/r-old", "broken"));

        ex.Message.ShouldBe("Subscription store is down.");
    }

    [Fact]
    public async Task Resolver_returning_a_tier_outside_the_policy_fails()
    {
        await using var app = await TestApp.StartAsync();

        var ex = await Should.ThrowAsync<InvalidOperationException>(() => app.GetAsync("/readings/r-old", "outsider"));

        ex.Message.ShouldContain("\"vip\"");
    }

    [Fact]
    public async Task App_without_a_resolver_does_not_start()
    {
        var ex = await Should.ThrowAsync<InvalidOperationException>(() => TestApp.StartAsync(registerResolver: false));

        ex.Message.ShouldStartWith("TierFence needs an ITierResolver");
    }

    [Fact]
    public async Task Startup_logs_the_policy_fingerprint()
    {
        await using var app = await TestApp.StartAsync();

        var log = app.Logs.ShouldHaveSingleItem();
        log.Level.ShouldBe(LogLevel.Information);
        log.Message.ShouldBe($"TierFence policy {app.Policy.Fingerprint} loaded with tiers guest, free, standard, premium.");
    }

    private static MetricCollector<long> Collect(TestApp app) =>
        new(app.Services.GetRequiredService<IMeterFactory>(), TierFenceMetrics.MeterName, TierFenceMetrics.Resolutions);

    private static void ShouldHaveTags(CollectedMeasurement<long> measurement, string tier, string reason)
    {
        measurement.Value.ShouldBe(1);
        measurement.Tags["tier"].ShouldBe(tier);
        measurement.Tags["reason"].ShouldBe(reason);
    }
}
