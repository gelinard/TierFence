using System.Security.Claims;

namespace TierFence;

/// <summary>Finds the tier of the caller behind a request.</summary>
/// <remarks>
/// If the lookup fails (for example the subscription store is down), let the exception escape.
/// Returning <see cref="TierResolution.Anonymous"/> instead would quietly downgrade paying callers.
/// </remarks>
public interface ITierResolver
{
    /// <summary>Resolves the tier for <paramref name="user"/>.</summary>
    /// <param name="user">The authenticated (or anonymous) caller.</param>
    /// <param name="cancellationToken">Cancelled when the request is aborted.</param>
    ValueTask<TierResolution> ResolveAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}
