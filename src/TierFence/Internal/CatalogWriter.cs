using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;

namespace TierFence.Internal;

internal sealed record CatalogFeature(string Name, Tier From);

internal sealed record CatalogType(string Name, string? DelayAnchorPath, IReadOnlyList<IReadOnlyList<ContractPath>> VisibleByRank);

/// <summary>
/// Writes the catalog: for every tier, which features it has and which JSON paths it sees per type.
/// The output is byte-for-byte deterministic (sorted, "\n" line endings) so the fingerprint is stable.
/// </summary>
internal static class CatalogWriter
{
    public const int Version = 1;
    private const string PublicGroup = "public";

    public static string Write(
        IReadOnlyList<Tier> tiers,
        IReadOnlyList<CatalogFeature> features,
        IReadOnlyList<TimeSpan?> delays,
        IReadOnlyList<CatalogType> types)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var options = new JsonWriterOptions
        {
            Indented = true,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        using (var writer = new Utf8JsonWriter(buffer, options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("catalogVersion", Version);

            writer.WriteStartArray("features");
            foreach (var feature in features)
            {
                writer.WriteStartObject();
                writer.WriteString("name", feature.Name);
                writer.WriteString("from", feature.From.Name);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            writer.WriteStartArray("tiers");
            foreach (var tier in tiers)
                WriteTier(writer, tier, features, delays[tier.Rank], types);
            writer.WriteEndArray();

            writer.WriteStartObject("delayAnchors");
            foreach (var type in types)
            {
                if (type.DelayAnchorPath is { } anchor)
                    writer.WriteString(type.Name, anchor);
            }

            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    private static void WriteTier(
        Utf8JsonWriter writer,
        Tier tier,
        IReadOnlyList<CatalogFeature> features,
        TimeSpan? delay,
        IReadOnlyList<CatalogType> types)
    {
        writer.WriteStartObject();
        writer.WriteString("name", tier.Name);
        writer.WriteNumber("rank", tier.Rank);

        if (delay is { } d)
            writer.WriteString("delay", XmlConvert.ToString(d));
        else
            writer.WriteNull("delay");

        writer.WriteStartArray("features");
        foreach (var feature in features.Where(f => f.From.Rank <= tier.Rank))
            writer.WriteStringValue(feature.Name);
        writer.WriteEndArray();

        writer.WriteStartObject("types");
        foreach (var type in types)
        {
            writer.WriteStartObject(type.Name);
            var visible = type.VisibleByRank[tier.Rank];
            var groups = new[] { (string?)null }.Concat(features.Select(f => (string?)f.Name));
            foreach (var group in groups)
            {
                var paths = visible.Where(p => p.Feature == group).Select(p => p.Path).Order(StringComparer.Ordinal).ToList();
                if (paths.Count == 0)
                    continue;

                writer.WriteStartArray(group ?? PublicGroup);
                foreach (var path in paths)
                    writer.WriteStringValue(path);
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
