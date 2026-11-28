using Azure.Identity;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TierFence;
using TierFence.Cosmos;

namespace WeatherStations;

/// <summary>The "Cosmos" configuration section.</summary>
public sealed class CosmosSettings
{
    /// <summary>The account endpoint in Azure. The app signs in with its managed identity, no keys.</summary>
    public string? Endpoint { get; set; }

    /// <summary>Only for the local emulator, whose key is public. Takes precedence over <see cref="Endpoint"/>.</summary>
    public string? EmulatorConnectionString { get; set; }

    public string Database { get; set; } = "weather";

    /// <summary>Create the database and container at startup. For local runs; in Azure, create them with infrastructure as code.</summary>
    public bool Provision { get; set; }
}

internal static class CosmosSetup
{
    /// <summary>One client for the whole app, as the SDK recommends.</summary>
    public static CosmosClient CreateClient(IServiceProvider services)
    {
        var settings = services.GetRequiredService<IOptions<CosmosSettings>>().Value;

        // System.Text.Json with the policy's names, and dates the delay filter can compare.
        var options = new CosmosClientOptions { ApplicationName = "weather-stations" }
            .UseTierFenceJson(services.GetRequiredService<TierPolicy>());

        if (!string.IsNullOrEmpty(settings.EmulatorConnectionString))
        {
            // The Linux emulator only speaks the gateway protocol and reports an internal address.
            options.ConnectionMode = ConnectionMode.Gateway;
            options.LimitToEndpoint = true;
            return new CosmosClient(settings.EmulatorConnectionString, options);
        }

        var endpoint = settings.Endpoint
            ?? throw new InvalidOperationException("Set Cosmos:Endpoint, or Cosmos:EmulatorConnectionString for the local emulator.");
        return new CosmosClient(endpoint, new DefaultAzureCredential(), options);
    }
}

/// <summary>Creates the database and container once at startup, when Cosmos:Provision is true.</summary>
internal sealed class CosmosProvisioning(CosmosClient client, IOptions<CosmosSettings> settings) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!settings.Value.Provision)
            return;

        var database = (await client.CreateDatabaseIfNotExistsAsync(settings.Value.Database, cancellationToken: cancellationToken)).Database;
        await database.CreateContainerIfNotExistsAsync(
            new ContainerProperties(ReadingStore.ContainerName, ReadingStore.PartitionKeyPath),
            cancellationToken: cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
