namespace TierFence.AspNetCore;

/// <summary>Names of the metrics TierFence records.</summary>
public static class TierFenceMetrics
{
    /// <summary>The meter name. Add it to your OpenTelemetry metrics setup.</summary>
    public const string MeterName = "TierFence";

    /// <summary>Counter of tier resolutions, tagged with <c>tier</c> and <c>reason</c> (<c>anonymous</c>, <c>resolved</c> or <c>unknown_user</c>).</summary>
    public const string Resolutions = "tierfence.resolutions";
}
