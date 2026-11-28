using System.Text.Json;
using Microsoft.Azure.Cosmos;
using TierFence.Cosmos.Internal;

namespace TierFence.Cosmos;

/// <summary>Configures a Cosmos client to store fenced types the way TierFence queries them.</summary>
public static class TierFenceCosmosClientOptionsExtensions
{
    /// <summary>
    /// Switches the client to System.Text.Json with the policy's JSON settings, so stored property
    /// names match the names in <see cref="TierPolicyCosmosExtensions.CreateCosmosQuery{T}"/>, and
    /// stores every <see cref="DateTimeOffset"/> as fixed-width UTC (<c>2026-03-14T09:30:00.0000000Z</c>),
    /// so the delay filter can compare them as strings.
    /// </summary>
    /// <param name="options">The client options to change.</param>
    /// <param name="policy">The policy whose JSON settings to use.</param>
    /// <returns>The same options, for chaining.</returns>
    public static CosmosClientOptions UseTierFenceJson(this CosmosClientOptions options, TierPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(policy);

        var json = new JsonSerializerOptions(policy.StorageJsonOptions);
        json.Converters.Insert(0, new FixedWidthUtcConverter());
        json.MakeReadOnly();

        options.UseSystemTextJsonSerializerWithOptions = json;
        return options;
    }
}
