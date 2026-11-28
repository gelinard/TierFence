namespace TierFence;

/// <summary>
/// Thrown at startup when the tier setup or a fenced type is invalid. <see cref="Errors"/> lists
/// every problem found, not just the first.
/// </summary>
public sealed class TierFenceConfigurationException : Exception
{
    /// <summary>Creates the exception from a list of problems.</summary>
    /// <param name="errors">One message per problem.</param>
    public TierFenceConfigurationException(IReadOnlyList<string> errors)
        : base(Format(errors))
    {
        Errors = errors;
    }

    /// <summary>One message per problem, in the order they were found.</summary>
    public IReadOnlyList<string> Errors { get; }

    private static string Format(IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var lines = errors.Select((error, i) => $"  {i + 1}. {error}");
        var count = errors.Count == 1 ? "1 problem" : $"{errors.Count} problems";
        return $"TierFence configuration is invalid ({count}):{Environment.NewLine}{string.Join(Environment.NewLine, lines)}";
    }
}
