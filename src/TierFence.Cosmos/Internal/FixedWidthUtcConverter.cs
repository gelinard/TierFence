using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TierFence.Cosmos.Internal;

/// <summary>
/// Writes <see cref="DateTimeOffset"/> as UTC with seven fractional digits, the format Cosmos DB
/// needs for range filters on strings. Reads any ISO 8601 value.
/// </summary>
internal sealed class FixedWidthUtcConverter : JsonConverter<DateTimeOffset>
{
    public const string Format = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    public static string ToCosmosString(DateTimeOffset value) =>
        value.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture);

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTimeOffset();

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(ToCosmosString(value));
}
