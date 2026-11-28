using TierFence;
using TierFence.AspNetCore.Internal;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using MvcJsonOptions = Microsoft.AspNetCore.Mvc.JsonOptions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers TierFence in an ASP.NET Core or Azure Functions app.</summary>
public static class TierFenceServiceCollectionExtensions
{
    /// <summary>
    /// Builds the <see cref="TierPolicy"/> right away, so a bad setup fails at startup, and registers it
    /// as a singleton. Also protects the app's response JSON options (minimal APIs and MVC) so fenced
    /// types can only be written through TierFence.
    /// </summary>
    /// <remarks>Register an <see cref="ITierResolver"/> as well; the app refuses to start without one.</remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Declares tiers, features, delays and types.</param>
    /// <exception cref="TierFenceConfigurationException">Lists every problem in the setup.</exception>
    public static IServiceCollection AddTierFence(this IServiceCollection services, Action<TierFenceBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(d => d.ServiceType == typeof(TierPolicy)))
            throw new InvalidOperationException("AddTierFence is called more than once. Declare everything in one call.");

        var policy = TierPolicy.Create(configure);

        services.AddSingleton(policy);
        services.AddSingleton<TierFenceRuntime>();
        services.AddMetrics();
        services.AddHostedService<TierFenceStartup>();
        services.PostConfigure<HttpJsonOptions>(o => TierFenceGuard.Protect(o.SerializerOptions));
        services.PostConfigure<MvcJsonOptions>(o => TierFenceGuard.Protect(o.JsonSerializerOptions));

        return services;
    }
}
