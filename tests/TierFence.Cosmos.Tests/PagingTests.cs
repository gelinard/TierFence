using Microsoft.Azure.Cosmos;
using TierFence.Cosmos.Tests.Support;

namespace TierFence.Cosmos.Tests;

/// <summary>Argument checks that happen before anything is sent to Cosmos.</summary>
public class PagingTests
{
    private static readonly QueryDefinition Query = new("SELECT * FROM c");

    [Fact]
    public async Task Malformed_cursor_is_an_argument_error()
    {
        using var client = OfflineClient();

        var ex = await Should.ThrowAsync<ArgumentException>(() =>
            client.GetContainer("db", "readings").ReadPageAsync<StationReading>(Query, "not base64!", pageSize: 10, cancellationToken: TestContext.Current.CancellationToken));

        ex.ParamName.ShouldBe("cursor");
    }

    [Fact]
    public async Task Page_size_must_be_at_least_one()
    {
        using var client = OfflineClient();

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() =>
            client.GetContainer("db", "readings").ReadPageAsync<StationReading>(Query, cursor: null, pageSize: 0, cancellationToken: TestContext.Current.CancellationToken));
    }

    // Never connects: the client only talks to the endpoint when a request is sent.
    private static CosmosClient OfflineClient() =>
        new($"AccountEndpoint=https://localhost:1/;AccountKey={Convert.ToBase64String(new byte[64])};");
}
