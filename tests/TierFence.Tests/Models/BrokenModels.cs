using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace TierFence.Tests.Models.Broken;

// Each type breaks exactly one rule. Tests register them one at a time with AddType<T>().

[TierFenced]
public sealed class ReadingWithUnannotatedGust
{
    [Public] public required string StationId { get; init; }

    [Gate("wind")] public double? WindSpeed { get; init; }

    public double? WindGust { get; init; }
}

[TierFenced]
public sealed class ReadingWithBothAnnotations
{
    [Public, Gate("wind")] public double? WindSpeed { get; init; }
}

[TierFenced]
public sealed class ReadingWithUndeclaredFeature
{
    [Gate("visibility")] public double? VisibilityKm { get; init; }
}

[TierFenced]
public sealed class ReadingWithEmptyGate
{
    [Gate("")] public double? WindSpeed { get; init; }
}

[TierFenced]
public sealed class ReadingWithPublicDictionary
{
    [Public] public Dictionary<string, double> Extras { get; init; } = [];
}

[TierFenced]
public sealed class ReadingWithPublicJsonNode
{
    [Public] public JsonNode? Raw { get; init; }
}

[TierFenced]
public sealed class ReadingWithPublicObject
{
    [Public] public object? Payload { get; init; }
}

[TierFenced]
public sealed class ReadingWithExtensionData
{
    [Public] public required string StationId { get; init; }

    [Public, JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
}

[TierFenced]
public sealed class ReadingWithCustomConverter
{
    [Public, JsonConverter(typeof(UpperCaseConverter))] public string? Conditions { get; init; }
}

[TierFenced]
public sealed class ReadingWithPolymorphicValue
{
    [Public] public Measurement? Value { get; init; }
}

[JsonDerivedType(typeof(Temperature), "temperature")]
public class Measurement;

public sealed class Temperature : Measurement
{
    public double Celsius { get; init; }
}

[TierFenced]
public sealed class ReadingWithUnfencedPublicChild
{
    [Public] public StationLocation? Location { get; init; }
}

public sealed class StationLocation
{
    public double Latitude { get; init; }

    public double Longitude { get; init; }
}

[TierFenced]
public sealed class ReadingWithTwoAnchors
{
    [Public, DelayAnchor] public DateTimeOffset ObservedAt { get; init; }

    [Public, DelayAnchor] public DateTimeOffset ReceivedAt { get; init; }
}

[TierFenced]
public sealed class ReadingWithStringAnchor
{
    [Public, DelayAnchor] public string? ObservedAt { get; init; }
}

// Forgot [TierFenced]: without the check, these gates would silently do nothing.
public sealed class ReadingWithoutTierFenced
{
    [Public] public required string StationId { get; init; }

    [Gate("wind")] public double? WindSpeed { get; init; }
}

public sealed class UpperCaseConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToUpperInvariant());
}
