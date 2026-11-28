using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TierFence.AspNetCore.Internal;

/// <summary>Checks the setup when the host starts and logs which policy is running.</summary>
internal sealed partial class TierFenceStartup(TierPolicy policy, IServiceProviderIsService services, ILogger<TierFenceStartup> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!services.IsService(typeof(ITierResolver)))
            throw new InvalidOperationException(TierFenceRuntime.NoResolverMessage);

        var tiers = string.Join(", ", policy.Tiers);
        LogPolicyLoaded(logger, policy.Fingerprint, tiers);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "TierFence policy {Fingerprint} loaded with tiers {Tiers}.")]
    private static partial void LogPolicyLoaded(ILogger logger, string fingerprint, string tiers);
}
