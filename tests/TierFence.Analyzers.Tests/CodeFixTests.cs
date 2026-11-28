using TierFence.Analyzers.Tests.Support;

namespace TierFence.Analyzers.Tests;

public class CodeFixTests
{
    [Fact]
    public async Task Adds_an_empty_gate_to_the_property()
    {
        var fixedCode = await Compiler.FixAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Public] public string StationId { get; set; } = "";

                /// <summary>Strongest gust in the last ten minutes.</summary>
                public double? WindGust { get; set; }
            }
            """);

        fixedCode.ShouldBeCode("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Public] public string StationId { get; set; } = "";

                /// <summary>Strongest gust in the last ten minutes.</summary>
                [Gate("")]
                public double? WindGust { get; set; }
            }
            """);
    }

    [Fact]
    public async Task Keeps_existing_attributes()
    {
        var fixedCode = await Compiler.FixAsync("""
            using System.Text.Json.Serialization;
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [JsonPropertyName("gust")]
                public double? WindGust { get; set; }
            }
            """);

        fixedCode.ShouldBeCode("""
            using System.Text.Json.Serialization;
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [JsonPropertyName("gust")]
                [Gate("")]
                public double? WindGust { get; set; }
            }
            """);
    }

    [Fact]
    public async Task Targets_the_property_on_a_positional_record()
    {
        var fixedCode = await Compiler.FixAsync("""
            using TierFence;

            [TierFenced]
            public record StationSummary([property: Public] string StationId, double? PeakGust);
            """);

        fixedCode.ShouldBeCode("""
            using TierFence;

            [TierFenced]
            public record StationSummary([property: Public] string StationId, [property: Gate("")] double? PeakGust);
            """);
    }

    [Fact]
    public async Task Qualifies_the_name_in_a_file_without_the_using()
    {
        var fixedCode = await Compiler.FixAsync("""
            [TierFence.TierFenced]
            public class StationReading
            {
                public double? WindGust { get; set; }
            }
            """);

        fixedCode.ShouldBeCode("""
            [TierFence.TierFenced]
            public class StationReading
            {
                [TierFence.Gate("")]
                public double? WindGust { get; set; }
            }
            """);
    }

    [Fact]
    public async Task Fixed_code_still_fails_until_the_feature_is_named()
    {
        var fixedCode = await Compiler.FixAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                public double? WindGust { get; set; }
            }
            """);

        var flags = await Compiler.AnalyzeAsync(fixedCode);

        flags.ShouldBe([
            new Flag("Gate(\"\")", "StationReading.WindGust: [Gate] needs a feature name. Use one declared with Feature(...)."),
        ]);
    }

    [Fact]
    public async Task Offers_a_gate_and_never_public()
    {
        var titles = await Compiler.FixTitlesAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                public double? WindGust { get; set; }
            }
            """);

        titles.ShouldBe(["Add [Gate(\"\")]"]);
    }

    [Fact]
    public async Task Offers_nothing_for_an_empty_gate_or_an_inherited_property()
    {
        var titles = await Compiler.FixTitlesAsync("""
            using TierFence;

            public class Entity
            {
                public string Id { get; set; } = "";
            }

            [TierFenced]
            public class StationReading : Entity
            {
                [Gate("")] public double? WindGust { get; set; }
            }
            """);

        titles.ShouldBeEmpty();
    }

    [Fact]
    public async Task Fix_all_gates_every_property_in_the_file()
    {
        var fixedCode = await Compiler.FixAllAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                public double? WindSpeed { get; set; }
                public double? WindGust { get; set; }
            }

            [TierFenced]
            public record StationSummary(string StationId);
            """);

        fixedCode.ShouldBeCode("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Gate("")]
                public double? WindSpeed { get; set; }
                [Gate("")]
                public double? WindGust { get; set; }
            }

            [TierFenced]
            public record StationSummary([property: Gate("")] string StationId);
            """);
    }
}
