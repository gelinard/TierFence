using TierFence.Analyzers.Tests.Support;

namespace TierFence.Analyzers.Tests;

/// <summary>TF0001 and the startup check must flag the same properties, or one of them is wrong.</summary>
public class AgreementTests
{
    private const string Code = """
        using System.Text.Json.Serialization;
        using TierFence;

        [TierFenced]
        public class StationReading
        {
            [Public] public string StationId { get; set; } = "";
            [Gate("wind")] public double? WindSpeed { get; set; }
            public double? WindGust { get; set; }
            [Gate("")] public double? Visibility { get; set; }
            [Gate(" ")] public double? Pressure { get; set; }
            public virtual double? Humidity { get; set; }
            [JsonIgnore] public string? Notes { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Label { get; set; }
            public string? ReviewedBy { private get; set; }
            public string ImportToken { set { } }
            internal string? Internal { get; set; }
            [JsonInclude] internal string? Included { get; set; }
            public static int Count { get; set; }
            public int this[int index] => index;
        }

        [TierFenced]
        public record StationSummary([property: Public] string StationId, double? PeakGust)
        {
            public int ReadingCount { get; init; }
        }

        public class Entity
        {
            public string Id { get; set; } = "";
            public virtual string? ETag { get; set; }
        }

        [TierFenced]
        public class Station : Entity
        {
            [Public] public override string? ETag { get; set; }
            [Public] public virtual string? Name { get; set; }
        }

        public class CoastalStation : Station
        {
            public override string? Name { get; set; }
            public double? WaveHeight { get; set; }
            public new string Id { get; set; } = "";
        }

        public static class Api
        {
            [TierFenced]
            public class Alert
            {
                public string? Text { get; set; }
            }
        }
        """;

    [Fact]
    public async Task Analyzer_and_startup_check_flag_the_same_properties()
    {
        var analyzer = (await Compiler.AnalyzeAsync(Code)).Select(f => f.Message);

        var startup = Compiler.StartupErrors(Code, f => f.Tiers("guest", "member").Feature("wind").From("member"))
            .Where(e => e.Contains(": has neither [Gate] nor [Public].", StringComparison.Ordinal)
                || e.Contains(": [Gate] needs a feature name.", StringComparison.Ordinal));

        // Guards against both sides finding nothing.
        analyzer.Count().ShouldBe(12);
        analyzer.Order(StringComparer.Ordinal).ShouldBe(startup.Distinct().Order(StringComparer.Ordinal));
    }
}
