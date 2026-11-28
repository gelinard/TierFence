using Microsoft.AspNetCore.Http;
using TierFence.AspNetCore.Internal;

namespace TierFence.AspNetCore;

/// <summary>Tier lookup for the current request.</summary>
public static class TierFenceHttpContextExtensions
{
    /// <summary>
    /// The caller's tier, resolved once per request through the registered <see cref="ITierResolver"/>.
    /// Use it to filter queries, for example with <see cref="TierPolicy.GetCutoff"/>.
    /// </summary>
    /// <param name="context">The current request.</param>
    public static ValueTask<TierResolution> GetTierAsync(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return TierFenceRuntime.From(context).ResolveAsync(context);
    }
}
