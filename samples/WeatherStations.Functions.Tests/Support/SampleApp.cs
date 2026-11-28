using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TierFence;
using TierFence.Cosmos.Tests.Support;

namespace WeatherStations.Tests.Support;

/// <summary>
/// The sample's services on the Cosmos emulator, each run with its own database. Functions are
/// called directly with an HTTP context, the way the Functions host calls them, and their results
/// are executed into a response.
/// </summary>
internal sealed class SampleApp : IAsyncDisposable
{
    private readonly IHost _host;

    private SampleApp(IHost host) => _host = host;

    public TierPolicy Policy => _host.Services.GetRequiredService<TierPolicy>();

    /// <summary>Log records written by TierFence.</summary>
    public IReadOnlyList<FakeLogRecord> Logs =>
        [.. _host.Services.GetFakeLogCollector().GetSnapshot().Where(r => r.Category?.StartsWith("TierFence", StringComparison.Ordinal) == true)];

    public static async Task<SampleApp> StartAsync(CosmosEmulator emulator)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            EnvironmentName = Environments.Development,
        });

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cosmos:EmulatorConnectionString"] = emulator.ConnectionString,
            ["Cosmos:Database"] = $"weather-{Guid.NewGuid():N}",
            ["Cosmos:Provision"] = "true",
        });
        builder.Logging.AddFakeLogging();
        builder.Services.AddWeatherStations(builder.Configuration);

        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        return new SampleApp(host);
    }

    /// <summary>Calls one function as <paramref name="caller"/> (a demo user name, or null for anonymous).</summary>
    public async Task<Response> CallAsync(
        Func<ReadingFunctions, HttpRequest, Task<IResult>> function,
        string? caller = null,
        string? query = null,
        object? json = null,
        string? ifMatch = null)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Response.Body = new MemoryStream();

        if (query is not null)
            http.Request.QueryString = new QueryString(query);
        if (caller is not null)
            http.Request.Headers.Authorization = $"Demo {caller}";
        if (ifMatch is not null)
            http.Request.Headers.IfMatch = ifMatch;
        if (json is not null)
        {
            http.Request.ContentType = "application/json";
            http.Request.Body = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(json, JsonSerializerOptions.Web));
        }

        DemoAuthentication.SignIn(http);

        var functions = ActivatorUtilities.CreateInstance<ReadingFunctions>(scope.ServiceProvider);
        var result = await function(functions, http.Request);
        await result.ExecuteAsync(http);

        http.Response.Body.Position = 0;
        using var reader = new StreamReader(http.Response.Body);
        return new Response(http.Response.StatusCode, http.Response.Headers, await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(TestContext.Current.CancellationToken);
        _host.Dispose();
    }
}

internal sealed record Response(int Status, IHeaderDictionary Headers, string Body);
