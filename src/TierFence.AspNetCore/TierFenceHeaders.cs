namespace TierFence.AspNetCore;

/// <summary>Response headers TierFence writes.</summary>
public static class TierFenceHeaders
{
    /// <summary>
    /// Comma-separated features the response uses but the caller's tier lacks, for example
    /// <c>humidity, wind</c>. A UI can use it to show a lock or an upgrade hint. Browsers only let
    /// scripts on other origins read it if CORS exposes it.
    /// </summary>
    public const string Withheld = "TierFence-Withheld";
}
