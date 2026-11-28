using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace TierFence.Internal;

/// <summary>A JSON path the serializer can write, and the feature that governs it (null when public).</summary>
internal sealed record ContractPath(string Path, string? Feature);

internal sealed record ContractShape(IReadOnlyList<ContractPath> Paths, IReadOnlySet<string> Features, string? DelayAnchorPath);

/// <summary>
/// Walks the serialization contract of a fenced type: nested objects, collections and fenced
/// children included. When given an error list it also checks every rule a fenced type must follow.
/// </summary>
internal sealed class ContractWalker
{
    private readonly JsonSerializerOptions _options;
    private readonly ICollection<string>? _errors;
    private readonly IReadOnlySet<string>? _declaredFeatures;
    private readonly string _rootName;
    private readonly List<ContractPath> _paths = [];
    private readonly SortedSet<string> _features = new(StringComparer.Ordinal);
    private readonly HashSet<Type> _visiting = [];
    private string? _delayAnchorPath;

    private ContractWalker(JsonSerializerOptions options, Type root, ICollection<string>? errors, IReadOnlySet<string>? declaredFeatures)
    {
        _options = options;
        _errors = errors;
        _declaredFeatures = declaredFeatures;
        _rootName = TypeNames.Short(root);
    }

    public static ContractShape Walk(
        JsonSerializerOptions options,
        Type root,
        ICollection<string>? errors = null,
        IReadOnlySet<string>? declaredFeatures = null)
    {
        var walker = new ContractWalker(options, root, errors, declaredFeatures);
        var opaque = walker.DescribeOpaque(root, property: null, out var info);

        if (opaque is null && info is { Kind: JsonTypeInfoKind.Object })
            walker.VisitObject(info, JsonPath.Root, gate: null, isRoot: true);
        else
            walker.Error($"{walker._rootName}: a [TierFenced] type must serialize as a plain JSON object, but it is {opaque ?? Describe(info!.Kind)}.");

        return new ContractShape(walker._paths, walker._features, walker._delayAnchorPath);
    }

    public static string StrayAttributes(string member, Type type) =>
        $"{member}: has TierFence attributes, but {TypeNames.Short(type)} is not [TierFenced], so nothing enforces them. Add [TierFenced] to the type.";

    private void VisitObject(JsonTypeInfo info, string path, string? gate, bool isRoot)
    {
        var type = info.Type;
        var fenced = Annotations.IsFenced(type);

        if (!fenced && gate is null)
        {
            Error($"{_rootName} {path}: {TypeNames.Short(type)} can be reached without a gate but is not [TierFenced]. Mark it [TierFenced], or put [Gate] on the property that holds it.");
            return;
        }

        // Recursive types: list each level once and stop.
        if (!_visiting.Add(type))
            return;

        var anchors = 0;
        foreach (var property in info.Properties)
        {
            var annotation = Annotations.Read(property.AttributeProvider);

            // Without a getter ([JsonIgnore], write-only, non-public getter) the serializer never writes it.
            if (property.Get is null && annotation.IsEmpty)
                continue;

            var member = $"{TypeNames.Short(type)}.{MemberName(property)}";
            var childPath = JsonPath.Child(path, property.Name);

            if (fenced)
            {
                CheckAnnotation(member, property, annotation);
                if (annotation.IsDelayAnchor)
                {
                    anchors++;
                    CheckDelayAnchor(member, property);
                    if (isRoot)
                        _delayAnchorPath = childPath;
                }

                if (!annotation.IsValid)
                    continue;
            }
            else if (!annotation.IsEmpty)
            {
                Error(StrayAttributes(member, type));
            }

            var governing = fenced ? annotation.Gate ?? gate : gate;
            _paths.Add(new ContractPath(childPath, governing));
            VisitValue(property.PropertyType, property, childPath, governing);
        }

        if (anchors > 1)
            Error($"{TypeNames.Short(type)}: has {anchors} [DelayAnchor] properties. A type can have only one.");

        _visiting.Remove(type);
    }

    private void VisitValue(Type type, JsonPropertyInfo? property, string path, string? gate)
    {
        var opaque = DescribeOpaque(type, property, out var info);
        if (opaque is not null)
        {
            if (gate is null)
                Error($"{_rootName} {path}: is {opaque}, which TierFence cannot see inside. Put [Gate] on the property that holds it, so the whole value is either shown or left out.");
            return;
        }

        if (info!.Kind == JsonTypeInfoKind.Object)
            VisitObject(info, path, gate, isRoot: false);
        else if (info.Kind == JsonTypeInfoKind.Enumerable)
            VisitValue(info.ElementType!, property: null, JsonPath.Items(path), gate);
    }

    private void CheckAnnotation(string member, JsonPropertyInfo property, Annotation annotation)
    {
        if (property.AttributeProvider is FieldInfo)
            Error($"{member}: is a field. TierFence attributes only work on properties, so make it a property.");
        else if (annotation.IsPublic && annotation.Gate is not null)
            Error($"{member}: has both [Gate] and [Public]. Pick one.");
        else if (!annotation.IsPublic && annotation.Gate is null)
            Error($"{member}: has neither [Gate] nor [Public]. Every property of a [TierFenced] type must say who can see it.");

        if (annotation.Gate is not { } feature)
            return;

        if (string.IsNullOrWhiteSpace(feature))
        {
            Error($"{member}: [Gate] needs a feature name. Use one declared with Feature(...).");
            return;
        }

        _features.Add(feature);
        if (_declaredFeatures is not null && !_declaredFeatures.Contains(feature))
        {
            var declared = _declaredFeatures.Count == 0 ? "none" : string.Join(", ", _declaredFeatures.Order(StringComparer.Ordinal));
            Error($"{member}: [Gate(\"{feature}\")] uses a feature that is not declared. Declared features: {declared}.");
        }
    }

    private void CheckDelayAnchor(string member, JsonPropertyInfo property)
    {
        var type = property.PropertyType;
        if (type != typeof(DateTimeOffset) && type != typeof(DateTimeOffset?))
            Error($"{member}: [DelayAnchor] must be a DateTimeOffset or DateTimeOffset?, not {TypeNames.Short(type)}.");
        else if (property.Get is null)
            Error($"{member}: [DelayAnchor] needs a getter, so the release time can be read.");
    }

    /// <summary>
    /// Fenced types reachable from <paramref name="type"/>, which itself may be a plain wrapper,
    /// a collection or a fenced type. Stops at each fenced type.
    /// </summary>
    public static IReadOnlyList<Type> FindFencedTypes(JsonSerializerOptions options, Type type)
    {
        var found = new List<Type>();
        Find(type, []);
        return found;

        void Find(Type current, HashSet<Type> seen)
        {
            current = Nullable.GetUnderlyingType(current) ?? current;
            if (!seen.Add(current) || current == typeof(object) || typeof(JsonNode).IsAssignableFrom(current))
                return;

            if (Annotations.IsFenced(current))
            {
                found.Add(current);
                return;
            }

            JsonTypeInfo info;
            try
            {
                info = options.GetTypeInfo(current);
            }
            catch (NotSupportedException)
            {
                return;
            }

            if (info.Kind == JsonTypeInfoKind.Object)
            {
                foreach (var property in info.Properties)
                    Find(property.PropertyType, seen);
            }
            else if (info.Kind is JsonTypeInfoKind.Enumerable or JsonTypeInfoKind.Dictionary)
            {
                Find(info.ElementType!, seen);
            }
        }
    }

    /// <summary>Returns why TierFence cannot see inside the value, or null when it can.</summary>
    private string? DescribeOpaque(Type type, JsonPropertyInfo? property, out JsonTypeInfo? info)
    {
        info = null;
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (property is { IsExtensionData: true })
            return "a [JsonExtensionData] property";
        if (property?.CustomConverter is { } propertyConverter && !IsBuiltIn(propertyConverter))
            return $"written by the custom converter {propertyConverter.GetType().Name}";
        if (type == typeof(object) || type == typeof(JsonElement) || type == typeof(JsonDocument) || typeof(JsonNode).IsAssignableFrom(type))
            return $"untyped JSON ({type.Name})";

        info = _options.GetTypeInfo(type);

        if (info.PolymorphismOptions is not null)
            return $"the polymorphic type {TypeNames.Short(type)}";
        if (info.Kind == JsonTypeInfoKind.Dictionary)
            return $"a dictionary ({TypeNames.Short(type)})";
        if (info.Kind == JsonTypeInfoKind.None && !IsBuiltIn(info.Converter))
            return $"written by the custom converter {info.Converter.GetType().Name}";

        return null;
    }

    private static bool IsBuiltIn(JsonConverter converter) =>
        converter.GetType().Assembly == typeof(JsonSerializer).Assembly;

    private static string MemberName(JsonPropertyInfo property) =>
        (property.AttributeProvider as MemberInfo)?.Name ?? property.Name;

    private static string Describe(JsonTypeInfoKind kind) => kind switch
    {
        JsonTypeInfoKind.Enumerable => "a collection",
        JsonTypeInfoKind.Dictionary => "a dictionary",
        _ => "a single value",
    };

    private void Error(string message) => _errors?.Add(message);
}
