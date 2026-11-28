using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TierFence.AspNetCore.Tests.Support;
using MvcJsonOptions = Microsoft.AspNetCore.Mvc.JsonOptions;

namespace TierFence.AspNetCore.Tests;

public class BypassGuardTests
{
    [Fact]
    public async Task Results_Ok_with_a_fenced_type_throws()
    {
        await using var app = await TestApp.StartAsync();

        var ex = await Should.ThrowAsync<InvalidOperationException>(() => app.GetAsync("/unfenced/r-old", "premium"));

        ex.Message.ShouldStartWith("StationReading is [TierFenced] but is being serialized without TierFence");
    }

    [Fact]
    public async Task Results_Ok_inside_a_fenced_group_still_throws()
    {
        await using var app = await TestApp.StartAsync();

        await Should.ThrowAsync<InvalidOperationException>(() => app.GetAsync("/readings/r-old/plain", "premium"));
    }

    [Fact]
    public async Task Mvc_json_options_are_protected_too()
    {
        await using var app = await TestApp.StartAsync();
        var options = app.Services.GetRequiredService<IOptions<MvcJsonOptions>>().Value.JsonSerializerOptions;

        Should.Throw<InvalidOperationException>(() => JsonSerializer.Serialize(new ReadingStore().Find("r-old"), options));
    }

    [Fact]
    public async Task Fenced_result_works_as_an_mvc_action_result()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddTierFence(f => f
                .Tiers("free", "standard")
                .Feature("humidity").From("free")
                .Feature("wind").From("standard")
                .AddType<StationReading>())
            .AddSingleton<ITierResolver, TestTierResolver>();
        await using var provider = services.BuildServiceProvider();

        var http = new DefaultHttpContext { RequestServices = provider };
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("caller", "free")], authenticationType: "test"));
        http.Response.Body = new MemoryStream();
        IActionResult result = TierFenceResults.Ok(new ReadingStore().Find("r-old"));

        await result.ExecuteResultAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()));

        http.Response.StatusCode.ShouldBe(200);
        http.Response.Body.Position = 0;
        var body = await new StreamReader(http.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken);
        body.ShouldContain("\"humidity\":87");
        body.ShouldNotContain("windSpeed");
    }

    [Fact]
    public void AddTierFence_twice_fails()
    {
        var services = new ServiceCollection().AddTierFence(f => f.Tiers("free").AddType<StationReading>().Feature("humidity").From("free").Feature("wind").From("free"));

        Should.Throw<InvalidOperationException>(() => services.AddTierFence(f => f.Tiers("free")));
    }
}
