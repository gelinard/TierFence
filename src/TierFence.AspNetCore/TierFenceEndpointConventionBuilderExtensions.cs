using Microsoft.AspNetCore.Http;
using TierFence.AspNetCore;

namespace Microsoft.AspNetCore.Builder;

/// <summary>Applies TierFence to minimal API endpoints.</summary>
public static class TierFenceEndpointConventionBuilderExtensions
{
    /// <summary>
    /// Writes the plain return values of these endpoints (or of every endpoint in a group) through
    /// TierFence, as if they were returned with <see cref="TierFenceResults.Ok{T}"/>. Handlers that
    /// return an <see cref="IResult"/> or a string are left alone.
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder type.</typeparam>
    /// <param name="builder">A route handler or route group builder.</param>
    public static TBuilder WithTierFence<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddEndpointFilter(static async (context, next) =>
        {
            var result = await next(context).ConfigureAwait(false);
            return result is null or IResult or string ? result : TierFenceResults.Ok(result);
        });
    }
}
