using Microsoft.CodeAnalysis;
using TierFence.Analyzers.Tests.Support;

namespace TierFence.Analyzers.Tests;

public class AnalyzerTests
{
    [Fact]
    public async Task Unannotated_property_is_reported_on_its_name()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Public] public string StationId { get; set; } = "";
                [Gate("wind")] public double? WindSpeed { get; set; }
                public double? WindGust { get; set; }
            }
            """);

        flags.ShouldBe([
            new Flag("WindGust", "StationReading.WindGust: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it."),
        ]);
    }

    [Fact]
    public void Is_an_error_with_a_help_link()
    {
        var descriptors = new UnannotatedPropertyAnalyzer().SupportedDiagnostics;

        descriptors.ShouldNotBeEmpty();
        descriptors.ShouldAllBe(d =>
            d.Id == "TF0001"
            && d.DefaultSeverity == DiagnosticSeverity.Error
            && d.IsEnabledByDefault
            && d.HelpLinkUri == "https://github.com/gelinard/TierFence/blob/main/docs/TF0001.md");
    }

    [Fact]
    public async Task Types_without_TierFenced_are_not_checked()
    {
        var flags = await Compiler.AnalyzeAsync("""
            public class StationReading
            {
                public double? WindGust { get; set; }
            }
            """);

        flags.ShouldBeEmpty();
    }

    [Fact]
    public async Task Properties_that_json_never_writes_need_no_attribute()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using System.Text.Json.Serialization;
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Public] public string StationId { get; set; } = "";
                [JsonIgnore] public string? Notes { get; set; }
                [JsonIgnore(Condition = JsonIgnoreCondition.Always)] public string? Draft { get; set; }
                public string? ReviewedBy { private get; set; }
                public string ImportToken { set { } }
                internal string? Internal { get; set; }
                protected string? Protected { get; set; }
                private string? Private { get; set; }
                public static int Count { get; set; }
                public int this[int index] => index;

                // These JSON does write.
                [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Label { get; set; }
                [JsonInclude] internal string? Included { get; set; }
                [JsonInclude] public string? IncludedWithPrivateGetter { private get; set; }
            }
            """);

        flags.Select(f => f.At).ShouldBe(["Label", "Included", "IncludedWithPrivateGetter"]);
    }

    [Fact]
    public async Task Positional_record_parameter_is_reported_on_the_parameter()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            [TierFenced]
            public record StationSummary([property: Public] string StationId, double? PeakGust)
            {
                public int Count { get; init; }
            }
            """);

        flags.Select(f => f.Message).ShouldBe([
            "StationSummary.PeakGust: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it.",
            "StationSummary.Count: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it.",
        ]);
        flags[0].At.ShouldBe("PeakGust");
    }

    [Fact]
    public async Task Subclass_of_a_fenced_type_is_fenced_and_base_problems_are_reported_once()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Public] public virtual string StationId { get; set; } = "";
                public double? WindGust { get; set; }
            }

            public class CoastalReading : StationReading
            {
                public override string StationId { get; set; } = "";
                public double? WaveHeight { get; set; }
            }
            """);

        flags.Select(f => f.Message.Split(':')[0]).ShouldBe(["StationReading.WindGust", "CoastalReading.WaveHeight"]);
    }

    [Fact]
    public async Task Override_gets_the_annotation_of_the_property_it_overrides_but_new_does_not()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Gate("wind")] public virtual double? WindGust { get; set; }
                [Public] public string StationId { get; set; } = "";
            }

            public class CoastalReading : StationReading
            {
                public override double? WindGust { get; set; }
                public new string StationId { get; set; } = "";
            }
            """);

        flags.Select(f => f.Message.Split(':')[0]).ShouldBe(["CoastalReading.StationId"]);
    }

    [Fact]
    public async Task Property_from_a_base_that_is_not_fenced_is_reported_on_the_fenced_type()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            public class Entity
            {
                public string Id { get; set; } = "";
                public virtual string? ETag { get; set; }
            }

            [TierFenced]
            public class StationReading : Entity
            {
                [Public] public override string? ETag { get; set; }
            }
            """);

        flags.ShouldBe([
            new Flag("StationReading", "StationReading.Id: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it."),
        ]);
    }

    [Fact]
    public async Task Gate_without_a_feature_name_is_reported_on_the_attribute()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            [TierFenced]
            public class StationReading
            {
                [Gate("")] public double? WindSpeed { get; set; }
                [Gate("  ")] public double? WindGust { get; set; }
                [Gate(null!)] public double? WindDirection { get; set; }
            }
            """);

        flags.ShouldBe([
            new Flag("Gate(\"\")", "StationReading.WindSpeed: [Gate] needs a feature name. Use one declared with Feature(...)."),
            new Flag("Gate(\"  \")", "StationReading.WindGust: [Gate] needs a feature name. Use one declared with Feature(...)."),
            new Flag("Gate(null!)", "StationReading.WindDirection: [Gate] needs a feature name. Use one declared with Feature(...)."),
        ]);
    }

    [Fact]
    public async Task Partial_type_is_reported_once_per_property()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            [TierFenced]
            public partial class StationReading
            {
                public double? WindGust { get; set; }
            }

            public partial class StationReading
            {
                public double? WindSpeed { get; set; }
            }
            """);

        flags.Select(f => f.At).ShouldBe(["WindGust", "WindSpeed"]);
    }

    [Fact]
    public async Task Nested_and_generic_types_are_named_like_the_startup_check_names_them()
    {
        var flags = await Compiler.AnalyzeAsync("""
            using TierFence;

            public static class Api
            {
                [TierFenced]
                public class Reading
                {
                    public double? WindGust { get; set; }
                }
            }

            [TierFenced]
            public class Page<T>
            {
                [Public] public List<T> Items { get; set; } = [];
                public int Total { get; set; }
            }
            """);

        flags.Select(f => f.Message.Split(':')[0]).ShouldBe(["Api.Reading.WindGust", "Page<T>.Total"]);
    }
}
