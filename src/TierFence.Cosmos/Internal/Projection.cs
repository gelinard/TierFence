using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Serialization.Metadata;

namespace TierFence.Cosmos.Internal;

/// <summary>The per-tier SELECT for one fenced type, built once per policy.</summary>
internal sealed class Projection
{
    private static readonly ConditionalWeakTable<TierPolicy, ConcurrentDictionary<Type, Projection>> Cache = new();

    private readonly string[] _selectByRank;

    private Projection(string[] selectByRank, string? anchorField)
    {
        _selectByRank = selectByRank;
        AnchorField = anchorField;
    }

    /// <summary>The delay anchor as a Cosmos expression, such as <c>c["observedAt"]</c>; null when the type has none.</summary>
    public string? AnchorField { get; }

    public static Projection For(TierPolicy policy, Type type) =>
        Cache.GetValue(policy, _ => new()).GetOrAdd(type, static (t, p) => Create(p, t), policy);

    public string SelectFor(TierPolicy policy, Tier tier)
    {
        // Throws for a tier from another policy.
        _ = policy.GetSerializerOptions(tier);
        return _selectByRank[tier.Rank];
    }

    private static Projection Create(TierPolicy policy, Type type)
    {
        // Throws for a type the policy doesn't know.
        _ = policy.GetVisiblePaths(type, policy.Tiers[0]);

        var full = policy.StorageJsonOptions.GetTypeInfo(type).Properties;
        var anchor = full.FirstOrDefault(Has<DelayAnchorAttribute>);

        var errors = new List<string>();
        foreach (var property in full.Where(p => p != anchor && Has<GateAttribute>(p)))
        {
            var member = $"{type.Name}.{(property.AttributeProvider as MemberInfo)?.Name ?? property.Name}";
            // Covers `required` members, [JsonRequired] and, with RespectRequiredConstructorParameters, constructor parameters.
            if (property.IsRequired)
                errors.Add($"{member}: is required, but a tier that can't see it gets documents without it, which can't be read back. Make it optional (drop `required`, or give the constructor parameter a default value) to use CreateCosmosQuery with this type.");
        }

        if (errors.Count > 0)
            throw new TierFenceConfigurationException(errors);

        var selects = policy.Tiers
            .Select(tier =>
            {
                var visible = policy.GetSerializerOptions(tier).GetTypeInfo(type).Properties
                    .Select(p => p.Name)
                    .ToHashSet(StringComparer.Ordinal);
                if (anchor is not null)
                    visible.Add(anchor.Name);
                return Select(full.Where(p => visible.Contains(p.Name)).Select(p => p.Name));
            })
            .ToArray();

        return new Projection(selects, anchor is null ? null : Field(anchor.Name));
    }

    private static string Select(IEnumerable<string> names) =>
        $"{{{string.Join(", ", names.Select(name => $"{Literal(name)}: {Field(name)}"))}}}";

    private static string Field(string name) => $"c[{Literal(name)}]";

    private static string Literal(string name)
    {
        var text = new StringBuilder(name.Length + 2).Append('"');
        foreach (var ch in name)
        {
            if (ch is '"' or '\\')
                text.Append('\\').Append(ch);
            else if (char.IsControl(ch))
                text.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
            else
                text.Append(ch);
        }

        return text.Append('"').ToString();
    }

    // Attribute.IsDefined honours `inherit` on properties; ICustomAttributeProvider.IsDefined does not.
    private static bool Has<T>(JsonPropertyInfo property)
        where T : Attribute =>
        property.AttributeProvider switch
        {
            MemberInfo member => Attribute.IsDefined(member, typeof(T), inherit: true),
            { } provider => provider.IsDefined(typeof(T), inherit: true),
            null => false,
        };
}
