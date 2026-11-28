using DotNet.Testcontainers.Builders;
using Microsoft.Azure.Cosmos;
using Testcontainers.CosmosDb;

[assembly: AssemblyFixture(typeof(TierFence.Cosmos.Tests.Support.CosmosEmulator))]

namespace TierFence.Cosmos.Tests.Support;

/// <summary>
/// One Cosmos DB emulator (the Linux vNext image in Docker) shared by every test in the assembly.
/// Set TIERFENCE_EMULATOR to "require" to fail when Docker is missing, or to "skip" to skip
/// emulator tests without trying. When it isn't set, they are skipped if Docker isn't available.
/// </summary>
public sealed class CosmosEmulator : IAsyncLifetime
{
    private const string Image = "mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-latest";

    private CosmosDbContainer? _container;
    private string? _skipReason;

    /// <summary>The emulator's connection string. Skips the calling test when there is no emulator.</summary>
    public string ConnectionString
    {
        get
        {
            Assert.SkipWhen(_skipReason is not null, _skipReason ?? "");
            return _container!.GetConnectionString();
        }
    }

    public async ValueTask InitializeAsync()
    {
        var mode = Environment.GetEnvironmentVariable("TIERFENCE_EMULATOR");
        if (mode == "skip")
        {
            _skipReason = "Emulator tests are skipped because TIERFENCE_EMULATOR is \"skip\".";
            return;
        }

        try
        {
            _container = new CosmosDbBuilder(Image).Build();
            await _container.StartAsync();
        }
        catch (DockerUnavailableException ex) when (mode != "require")
        {
            _skipReason = $"Emulator tests need Docker, which isn't available: {ex.Message}";
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }

    /// <summary>
    /// A client for the emulator. The vNext emulator only speaks the gateway protocol and reports
    /// an internal address, so the client must stay on the given endpoint.
    /// </summary>
    public CosmosClient CreateClient(CosmosClientOptions options)
    {
        options.ConnectionMode = ConnectionMode.Gateway;
        options.LimitToEndpoint = true;
        return new CosmosClient(ConnectionString, options);
    }

    /// <summary>A new container in a new database, partitioned on /stationId.</summary>
    public static async Task<Container> CreateContainerAsync(CosmosClient client)
    {
        var database = (await client.CreateDatabaseIfNotExistsAsync($"db-{Guid.NewGuid():N}")).Database;
        return (await database.CreateContainerIfNotExistsAsync("readings", "/stationId")).Container;
    }
}
