using System.Security.Claims;
using TierFence;

namespace WeatherStations;

/// <summary>Finds the caller's tier from their subscription.</summary>
public sealed class SubscriptionTierResolver(TierPolicy policy, DemoSubscriptions subscriptions) : ITierResolver
{
    public async ValueTask<TierResolution> ResolveAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.Identity?.IsAuthenticated != true)
            return TierResolution.Anonymous;

        // Let lookup errors escape. A failed lookup must not quietly downgrade a paying caller.
        var plan = await subscriptions.FindPlanAsync(user.FindFirstValue("sub")!, cancellationToken);

        return plan is null ? TierResolution.UnknownUser : TierResolution.Resolved(policy.GetTier(plan));
    }
}

/// <summary>
/// Stands in for your subscription database. Each demo user is named after their plan ("free",
/// "standard" or "premium"); anyone else is signed in but has no subscription.
/// </summary>
public sealed class DemoSubscriptions
{
    private static readonly HashSet<string> Plans = ["free", "standard", "premium"];

    public Task<string?> FindPlanAsync(string userId, CancellationToken cancellationToken) =>
        Task.FromResult(Plans.Contains(userId) ? userId : null);
}
