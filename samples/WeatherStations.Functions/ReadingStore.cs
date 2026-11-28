using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using TierFence;
using TierFence.Cosmos;

namespace WeatherStations;

/// <summary>The one place that knows where readings live: their container and partition key.</summary>
public sealed class ReadingStore(CosmosClient client, IOptions<CosmosSettings> settings, TierPolicy policy)
{
    public const string ContainerName = "readings";
    public const string PartitionKeyPath = "/stationId";

    // Writes don't need the document echoed back, which saves bandwidth.
    private static readonly ItemRequestOptions CreateOptions = new() { EnableContentResponseOnWrite = false };

    private readonly Container _container = client.GetContainer(settings.Value.Database, ContainerName);

    /// <summary>One page of a station's readings, newest first, with only what the tier may see.</summary>
    public Task<CosmosPage<StationReading>> ListAsync(string stationId, Tier tier, string? cursor, int pageSize, CancellationToken cancellationToken)
    {
        var query = policy.CreateCosmosQuery<StationReading>(tier, where: "c.stationId = @stationId", orderBy: "c.observedAt DESC")
            .WithParameter("@stationId", stationId);

        return _container.ReadPageAsync<StationReading>(query, cursor, pageSize, KeyOf(stationId), cancellationToken);
    }

    /// <summary>
    /// A point read is the cheapest way to get one item. It loads the whole document; the response
    /// still leaves out what the tier can't see, and hides the item if it isn't released yet.
    /// </summary>
    public async Task<StationReading?> FindAsync(string stationId, string id, CancellationToken cancellationToken)
    {
        try
        {
            return (await _container.ReadItemAsync<StationReading>(id, KeyOf(stationId), cancellationToken: cancellationToken)).Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>Creates a reading and returns its ETag. Throws a 409 <see cref="CosmosException"/> if the id is taken.</summary>
    public async Task<string> CreateAsync(StationReading reading, CancellationToken cancellationToken) =>
        (await _container.CreateItemAsync(reading, KeyOf(reading.StationId), CreateOptions, cancellationToken)).ETag;

    /// <summary>
    /// Replaces a reading only if it still has the given ETag, and returns the new one. Throws a 412
    /// <see cref="CosmosException"/> if someone changed it in the meantime, or a 404 if it's gone.
    /// </summary>
    public async Task<string> ReplaceAsync(StationReading reading, string ifMatch, CancellationToken cancellationToken)
    {
        var options = new ItemRequestOptions { IfMatchEtag = ifMatch, EnableContentResponseOnWrite = false };
        return (await _container.ReplaceItemAsync(reading, reading.Id, KeyOf(reading.StationId), options, cancellationToken)).ETag;
    }

    private static PartitionKey KeyOf(string stationId) => new(stationId);
}
