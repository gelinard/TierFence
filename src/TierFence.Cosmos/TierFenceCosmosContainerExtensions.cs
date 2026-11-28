using System.Buffers.Text;
using System.Net;
using System.Text;
using Microsoft.Azure.Cosmos;

namespace TierFence.Cosmos;

/// <summary>Cursor paging for Cosmos DB queries.</summary>
public static class TierFenceCosmosContainerExtensions
{
    private const string InvalidCursor = "The cursor is not valid for this query.";

    /// <summary>
    /// Reads one page of up to <paramref name="pageSize"/> items, so a request never loads a whole
    /// result set. The cursor is the Cosmos continuation token, made URL-safe.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="container">The container to query.</param>
    /// <param name="query">The query, for example from <see cref="TierPolicyCosmosExtensions.CreateCosmosQuery{T}"/>.</param>
    /// <param name="cursor">The previous page's <see cref="CosmosPage{T}.NextCursor"/>, or null or empty for the first page.</param>
    /// <param name="pageSize">The most items to return. Check the caller's value against your own maximum first.</param>
    /// <param name="partitionKey">Limits the query to one partition, which is cheaper. Use it whenever the query filters on the partition key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="ArgumentException">The cursor is not valid for this query.</exception>
    public static async Task<CosmosPage<T>> ReadPageAsync<T>(
        this Container container,
        QueryDefinition query,
        string? cursor,
        int pageSize,
        PartitionKey? partitionKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var continuation = string.IsNullOrEmpty(cursor) ? null : Decode(cursor);
        var options = new QueryRequestOptions { MaxItemCount = pageSize };
        if (partitionKey is { } key)
            options.PartitionKey = key;

        var items = new List<T>();
        string? next = null;
        try
        {
            using var feed = container.GetItemQueryIterator<T>(query, continuation, options);

            // Cosmos can return an empty page before the end, so keep reading until something arrives.
            while (items.Count == 0 && feed.HasMoreResults)
            {
                var response = await feed.ReadNextAsync(cancellationToken).ConfigureAwait(false);
                items.AddRange(response);
                next = response.ContinuationToken;
            }
        }
        catch (CosmosException ex) when (continuation is not null && ex.StatusCode == HttpStatusCode.BadRequest)
        {
            throw new ArgumentException(InvalidCursor, nameof(cursor), ex);
        }

        return new CosmosPage<T>(items, next is null ? null : Base64Url.EncodeToString(Encoding.UTF8.GetBytes(next)));
    }

    private static string Decode(string cursor)
    {
        try
        {
            return Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor));
        }
        catch (FormatException ex)
        {
            throw new ArgumentException(InvalidCursor, nameof(cursor), ex);
        }
    }
}
