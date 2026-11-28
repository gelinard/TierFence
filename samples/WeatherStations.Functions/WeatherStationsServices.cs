using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TierFence;

namespace WeatherStations;

public static class WeatherStationsServices
{
    /// <summary>
    /// Who sees what. Lower tiers see new readings an hour late. Every [Gate] in this assembly must
    /// use one of these features, and every feature must be used, or the app doesn't start.
    /// </summary>
    public static void ConfigureTiers(TierFenceBuilder tiers) => tiers
        .Tiers("guest", "free", "standard", "premium")
        .Feature("humidity").From("free")
        .Feature("wind").From("standard")
        .Feature("raw-sensor").From("premium")
        .Delay(TimeSpan.FromMinutes(60), "guest", "free")
        .AddTypesFrom(typeof(StationReading).Assembly);

    public static IServiceCollection AddWeatherStations(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTierFence(ConfigureTiers);
        services.AddScoped<ITierResolver, SubscriptionTierResolver>();
        services.AddSingleton<DemoSubscriptions>();

        services.Configure<CosmosSettings>(configuration.GetSection("Cosmos"));
        services.AddSingleton(CosmosSetup.CreateClient);
        services.AddHostedService<CosmosProvisioning>();
        services.AddSingleton<ReadingStore>();

        return services;
    }
}
