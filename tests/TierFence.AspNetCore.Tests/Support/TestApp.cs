using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace TierFence.AspNetCore.Tests.Support;

/// <summary>
/// A small minimal API app on a test server. Callers are picked with the X-Test-Caller header:
/// no header is anonymous, a tier name resolves to that tier, "nobody" has no tier record,
/// "broken" makes the lookup fail and "outsider" returns a tier the policy doesn't have.
/// </summary>
internal sealed class TestApp : IAsyncDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly WebApplication _app;

    private TestApp(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    public HttpClient Client { get; }

    public IServiceProvider Services => _app.Services;

    public TierPolicy Policy => _app.Services.GetRequiredService<TierPolicy>();

    /// <summary>Log records written by TierFence itself.</summary>
    public IReadOnlyList<FakeLogRecord> Logs =>
        [.. _app.Services.GetFakeLogCollector().GetSnapshot().Where(r => r.Category?.StartsWith("TierFence", StringComparison.Ordinal) == true)];

    public static async Task<TestApp> StartAsync(bool registerResolver = true)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "Test" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddFakeLogging();

        builder.Services.AddTierFence(f => f
            .Tiers("guest", "free", "standard", "premium")
            .Feature("humidity").From("free")
            .Feature("wind").From("standard")
            .Delay(TimeSpan.FromMinutes(60), "guest", "free")
            .AddType<StationReading>()
            .UseTimeProvider(new FixedClock(Now)));

        if (registerResolver)
            builder.Services.AddSingleton<ITierResolver, TestTierResolver>();

        builder.Services.AddSingleton<ReadingStore>();

        var app = builder.Build();
        app.Use(SignInFromHeader);
        MapEndpoints(app);

        try
        {
            await app.StartAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return new TestApp(app);
    }

    public Task<HttpResponseMessage> GetAsync(string url, string? caller = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (caller is not null)
            request.Headers.Add("X-Test-Caller", caller);

        return Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private static async Task SignInFromHeader(HttpContext context, RequestDelegate next)
    {
        if (context.Request.Headers.TryGetValue("X-Test-Caller", out var caller))
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("caller", caller.ToString())], authenticationType: "test"));

        await next(context);
    }

    private static void MapEndpoints(WebApplication app)
    {
        var readings = app.MapGroup("/readings").WithTierFence();

        // The right way: filter by the caller's cutoff and return the plain list.
        readings.MapGet("/", async (HttpContext http, TierPolicy policy, ReadingStore store) =>
        {
            var tier = (await http.GetTierAsync()).Tier;
            return store.List(policy.GetCutoff(tier));
        });

        // A query that forgot the delay filter.
        readings.MapGet("/unfiltered", (ReadingStore store) => store.List(cutoff: null));

        readings.MapGet("/{id}", (string id, ReadingStore store) =>
            store.Find(id) is { } reading ? TierFenceResults.Ok(reading) : Results.NotFound());

        // An IResult inside a fenced group is left alone, so the guard still applies.
        readings.MapGet("/{id}/plain", (string id, ReadingStore store) => Results.Ok(store.Find(id)));

        app.MapGet("/page", async (HttpContext http, TierPolicy policy, ReadingStore store) =>
        {
            var tier = (await http.GetTierAsync()).Tier;
            return TierFenceResults.Ok(new ReadingPage(store.List(policy.GetCutoff(tier)), NextCursor: null));
        });

        // Outside any fenced group and without TierFenceResults.
        app.MapGet("/unfenced/{id}", (string id, ReadingStore store) => Results.Ok(store.Find(id)));
    }
}

internal sealed class TestTierResolver(TierPolicy policy) : ITierResolver
{
    public ValueTask<TierResolution> ResolveAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.Identity?.IsAuthenticated != true)
            return ValueTask.FromResult(TierResolution.Anonymous);

        return user.FindFirstValue("caller") switch
        {
            "broken" => throw new InvalidOperationException("Subscription store is down."),
            "nobody" => ValueTask.FromResult(TierResolution.UnknownUser),
            "outsider" => ValueTask.FromResult(TierResolution.Resolved(new Tier("vip", 9))),
            var name => ValueTask.FromResult(TierResolution.Resolved(policy.GetTier(name!))),
        };
    }
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
