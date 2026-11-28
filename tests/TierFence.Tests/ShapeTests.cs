using TierFence.Tests.Models.Broken;
using TierFence.Tests.Support;

namespace TierFence.Tests;

/// <summary>Shapes TierFence cannot see inside are only allowed behind a gate.</summary>
public class ShapeTests
{
    [Fact]
    public void Public_dictionary_fails()
    {
        Policies.FailsWith<ReadingWithPublicDictionary>().Errors.ShouldBe([
            "ReadingWithPublicDictionary $.extras: is a dictionary (Dictionary<String, Double>), which TierFence cannot see inside. Put [Gate] on the property that holds it, so the whole value is either shown or left out.",
        ]);
    }

    [Fact]
    public void Public_json_node_fails()
    {
        ShouldFailAt<ReadingWithPublicJsonNode>("$.raw", "untyped JSON (JsonNode)");
    }

    [Fact]
    public void Public_object_fails()
    {
        ShouldFailAt<ReadingWithPublicObject>("$.payload", "untyped JSON (Object)");
    }

    [Fact]
    public void Extension_data_fails()
    {
        ShouldFailAt<ReadingWithExtensionData>("$.extra", "a [JsonExtensionData] property");
    }

    [Fact]
    public void Custom_converter_fails()
    {
        ShouldFailAt<ReadingWithCustomConverter>("$.conditions", "written by the custom converter UpperCaseConverter");
    }

    [Fact]
    public void Polymorphic_type_fails()
    {
        ShouldFailAt<ReadingWithPolymorphicValue>("$.value", "the polymorphic type Measurement");
    }

    [Fact]
    public void Unfenced_child_reachable_without_a_gate_fails()
    {
        Policies.FailsWith<ReadingWithUnfencedPublicChild>().Errors.ShouldBe([
            "ReadingWithUnfencedPublicChild $.location: StationLocation can be reached without a gate but is not [TierFenced]. Mark it [TierFenced], or put [Gate] on the property that holds it.",
        ]);
    }

    [Fact]
    public void Opaque_shapes_behind_a_gate_are_allowed()
    {
        // StationReading.Sensors is gated and holds a dictionary and an unfenced type.
        Should.NotThrow(() => Policies.Weather());
    }

    private static void ShouldFailAt<T>(string path, string reason)
    {
        var ex = Policies.FailsWith<T>();
        ex.Errors.ShouldContain(e => e.StartsWith($"{typeof(T).Name} {path}: is {reason},", StringComparison.Ordinal));
    }
}
