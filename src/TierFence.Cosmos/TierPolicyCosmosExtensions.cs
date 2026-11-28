using System.Text;
using Microsoft.Azure.Cosmos;
using TierFence.Cosmos.Internal;

namespace TierFence.Cosmos;

/// <summary>Builds Cosmos DB queries that respect a tier.</summary>
public static class TierPolicyCosmosExtensions
{
    /// <summary>The query parameter that holds the delay cutoff. Don't use this name for your own parameters.</summary>
    public const string CutoffParameter = "@tierFenceCutoff";

    /// <summary>
    /// Builds a query that selects only the top-level properties <paramref name="tier"/> can see
    /// (and the delay anchor, which the serializer needs) and, for a delayed tier, only items released
    /// to it. Nested objects are loaded whole and trimmed when the response is written. The stored
    /// documents must have the shape of <typeparamref name="T"/>, written with
    /// <see cref="TierFenceCosmosClientOptionsExtensions.UseTierFenceJson"/>.
    /// </summary>
    /// <typeparam name="T">A fenced type registered with the policy.</typeparam>
    /// <param name="policy">The policy.</param>
    /// <param name="tier">The caller's tier.</param>
    /// <param name="where">An optional condition on the document alias <c>c</c>, such as <c>c.stationId = @stationId</c>. Add its parameters to the returned query.</param>
    /// <param name="orderBy">An optional sort on <c>c</c>, such as <c>c.observedAt DESC</c>.</param>
    /// <returns>The query, with the cutoff parameter already set.</returns>
    /// <exception cref="TierFenceConfigurationException"><typeparamref name="T"/> can't be read back from a partial document.</exception>
    public static QueryDefinition CreateCosmosQuery<T>(this TierPolicy policy, Tier tier, string? where = null, string? orderBy = null)
    {
        ArgumentNullException.ThrowIfNull(policy);

        var projection = Projection.For(policy, typeof(T));
        var cutoff = projection.AnchorField is null ? null : policy.GetCutoff(tier);

        var text = new StringBuilder("SELECT VALUE ").Append(projection.SelectFor(policy, tier)).Append(" FROM c");

        // The tier's condition comes first, so nothing in yours can cut it off.
        var conditions = new List<string>(2);
        if (cutoff is not null)
            conditions.Add($"{projection.AnchorField} <= {CutoffParameter}");
        if (!string.IsNullOrWhiteSpace(where))
            conditions.Add($"({where})");
        if (conditions.Count > 0)
            text.Append(" WHERE ").AppendJoin(" AND ", conditions);

        if (!string.IsNullOrWhiteSpace(orderBy))
            text.Append(" ORDER BY ").Append(orderBy);

        var query = new QueryDefinition(text.ToString());
        return cutoff is { } value
            ? query.WithParameter(CutoffParameter, FixedWidthUtcConverter.ToCosmosString(value))
            : query;
    }
}
