namespace TierFence.Cosmos;

/// <summary>One page of query results.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Items">The items on this page.</param>
/// <param name="NextCursor">Pass it back to get the next page; null on the last page.</param>
public sealed record CosmosPage<T>(IReadOnlyList<T> Items, string? NextCursor);
