namespace TierFence.AspNetCore;

/// <summary>Creates results that write fenced values for the caller's tier.</summary>
public static class TierFenceResults
{
    /// <summary>
    /// A 200 response with <paramref name="value"/> written for the caller's tier. Works in minimal APIs,
    /// MVC controllers and Azure Functions with ASP.NET Core integration.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value to write.</param>
    public static TierFencedResult<T> Ok<T>(T value) => new(value);
}
