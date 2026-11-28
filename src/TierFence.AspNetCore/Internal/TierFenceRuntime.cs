using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TierFence.AspNetCore.Internal;

/// <summary>Resolves the caller's tier once per request and writes fenced responses.</summary>
internal sealed partial class TierFenceRuntime
{
    internal const string NoResolverMessage =
        "TierFence needs an ITierResolver to find each caller's tier. Register one, for example services.AddScoped<ITierResolver, MyTierResolver>().";

    private static readonly object CacheKey = new();

    private readonly TierPolicy _policy;
    private readonly ILogger _logger;
    private readonly Counter<long> _resolutions;

    public TierFenceRuntime(TierPolicy policy, ILogger<TierFenceRuntime> logger, IMeterFactory meterFactory)
    {
        _policy = policy;
        _logger = logger;
        _resolutions = meterFactory
            .Create(TierFenceMetrics.MeterName)
            .CreateCounter<long>(TierFenceMetrics.Resolutions, unit: "{resolution}", description: "Tier resolutions by tier and reason.");
    }

    public static TierFenceRuntime From(HttpContext context) =>
        context.RequestServices.GetService<TierFenceRuntime>()
        ?? throw new InvalidOperationException("TierFence is not registered. Call services.AddTierFence(...) at startup.");

    public async ValueTask<TierResolution> ResolveAsync(HttpContext context)
    {
        if (context.Items.TryGetValue(CacheKey, out var cached) && cached is TierResolution known)
            return known;

        var resolver = context.RequestServices.GetService<ITierResolver>()
            ?? throw new InvalidOperationException(NoResolverMessage);

        // A resolver that throws fails the request. That is deliberate: never downgrade on errors.
        var resolution = Normalize(await resolver.ResolveAsync(context.User, context.RequestAborted).ConfigureAwait(false));

        if (resolution.Reason == TierResolutionReason.UnknownUser)
            LogUnknownUser(_logger, resolution.Tier.Name);

        _resolutions.Add(
            1,
            new KeyValuePair<string, object?>("tier", resolution.Tier.Name),
            new KeyValuePair<string, object?>("reason", ReasonTag(resolution.Reason)));

        context.Items[CacheKey] = resolution;
        return resolution;
    }

    public async Task WriteAsync(HttpContext context, object? value, Type declaredType, int statusCode)
    {
        var tier = (await ResolveAsync(context).ConfigureAwait(false)).Tier;
        var response = context.Response;

        if (value is not null && !_policy.IsItemReleased(value, tier))
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var type = value?.GetType() ?? declaredType;
        byte[] body;
        try
        {
            // Serialize fully before writing, so a failure can still change the status code.
            body = JsonSerializer.SerializeToUtf8Bytes(value, type, _policy.GetSerializerOptions(tier));
        }
        catch (UnreleasedItemException ex)
        {
            LogUnreleasedItem(_logger, ex, tier.Name, ex.ItemType.Name);
            response.StatusCode = StatusCodes.Status500InternalServerError;
            return;
        }

        var withheld = _policy.GetWithheldFeatures(type, tier);
        if (withheld.Count > 0)
            response.Headers[TierFenceHeaders.Withheld] = string.Join(", ", withheld);

        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength = body.Length;
        await response.Body.WriteAsync(body, context.RequestAborted).ConfigureAwait(false);
    }

    private TierResolution Normalize(TierResolution resolution) => resolution.Reason switch
    {
        TierResolutionReason.Anonymous or TierResolutionReason.UnknownUser => resolution with { Tier = _policy.Tiers[0] },
        TierResolutionReason.Resolved when _policy.TryGetTier(resolution.Tier.Name, out var tier) && tier == resolution.Tier => resolution,
        TierResolutionReason.Resolved => throw new InvalidOperationException(
            $"The ITierResolver returned tier \"{resolution.Tier.Name}\" with rank {resolution.Tier.Rank}, which is not a tier of the policy. Get tiers from TierPolicy.GetTier."),
        _ => throw new InvalidOperationException($"Unknown {nameof(TierResolutionReason)} {resolution.Reason}."),
    };

    private static string ReasonTag(TierResolutionReason reason) => reason switch
    {
        TierResolutionReason.Anonymous => "anonymous",
        TierResolutionReason.Resolved => "resolved",
        _ => "unknown_user",
    };

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning,
        Message = "A signed-in caller has no tier record, so they get the lowest tier \"{Tier}\". Check that every user has a subscription record.")]
    private static partial void LogUnknownUser(ILogger logger, string tier);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error,
        Message = "A response for tier \"{Tier}\" contained a {ItemType} that is not released yet, so TierFence returned 500 instead. The query is missing the delay filter (TierPolicy.GetCutoff).")]
    private static partial void LogUnreleasedItem(ILogger logger, Exception exception, string tier, string itemType);
}
