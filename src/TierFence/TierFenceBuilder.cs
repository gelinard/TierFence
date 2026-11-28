using System.Reflection;
using System.Text.Json;
using TierFence.Internal;

namespace TierFence;

/// <summary>
/// Declares tiers, features, delays and fenced types. Use it through <see cref="TierPolicy.Create"/>.
/// Nothing is checked until the policy is built; then every problem is reported at once.
/// </summary>
public sealed class TierFenceBuilder
{
    private const string ReservedFeature = "public";

    private readonly List<string> _errors = [];
    private readonly List<(string Name, string From)> _features = [];
    private readonly List<(TimeSpan Delay, string[] Tiers)> _delays = [];
    private readonly List<Type> _types = [];
    private readonly List<Assembly> _assemblies = [];
    private string[]? _tiers;
    private JsonSerializerOptions _jsonOptions = JsonSerializerOptions.Web;
    private TimeProvider _timeProvider = TimeProvider.System;

    internal TierFenceBuilder()
    {
    }

    /// <summary>Declares the tiers, lowest first. Each tier sees everything the tiers below it see.</summary>
    /// <param name="names">Tier names, lowest first.</param>
    public TierFenceBuilder Tiers(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (_tiers is not null)
            _errors.Add("Tiers(...) is called more than once. Declare all tiers in one call, lowest first.");

        _tiers = names;
        return this;
    }

    /// <summary>Declares a feature. Follow it with <see cref="FeatureBuilder.From"/>.</summary>
    /// <param name="name">The feature name used in <see cref="GateAttribute"/>.</param>
    public FeatureBuilder Feature(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new FeatureBuilder(this, name);
    }

    /// <summary>
    /// Delays new items for the given tiers: they see an item only once its
    /// <see cref="DelayAnchorAttribute"/> is at least <paramref name="delay"/> old.
    /// </summary>
    /// <param name="delay">How long the tiers wait. Must be positive.</param>
    /// <param name="tiers">The delayed tiers.</param>
    public TierFenceBuilder Delay(TimeSpan delay, params string[] tiers)
    {
        ArgumentNullException.ThrowIfNull(tiers);
        _delays.Add((delay, tiers));
        return this;
    }

    /// <summary>Registers one <see cref="TierFencedAttribute"/> type.</summary>
    /// <typeparam name="T">The fenced type.</typeparam>
    public TierFenceBuilder AddType<T>()
    {
        _types.Add(typeof(T));
        return this;
    }

    /// <summary>
    /// Registers every <see cref="TierFencedAttribute"/> type in <paramref name="assembly"/>. Types
    /// that carry TierFence attributes but forgot <see cref="TierFencedAttribute"/> are reported.
    /// </summary>
    /// <param name="assembly">The assembly to scan.</param>
    public TierFenceBuilder AddTypesFrom(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        _assemblies.Add(assembly);
        return this;
    }

    /// <summary>
    /// Sets the serializer options that tier options are derived from, so naming policy and
    /// converters match the rest of your app. Defaults to <see cref="JsonSerializerOptions.Web"/>.
    /// The options are copied, not modified or frozen.
    /// </summary>
    /// <param name="options">The base options.</param>
    public TierFenceBuilder UseJsonOptions(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _jsonOptions = options;
        return this;
    }

    /// <summary>Sets the clock used for delays. Defaults to <see cref="TimeProvider.System"/>.</summary>
    /// <param name="timeProvider">The clock.</param>
    public TierFenceBuilder UseTimeProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        return this;
    }

    internal TierFenceBuilder AddFeature(string name, string from)
    {
        _features.Add((name, from));
        return this;
    }

    internal TierPolicy Build()
    {
        var errors = new List<string>(_errors);

        var tiers = BuildTiers(errors);
        var featureRanks = BuildFeatures(tiers, errors);
        var delays = BuildDelays(tiers, errors);
        var roots = FindTypes(errors);

        var inspect = TierPolicy.CopyOptions(_jsonOptions, BypassGuard.Remove);
        var declared = featureRanks.Keys.ToHashSet(StringComparer.Ordinal);
        var shapes = new Dictionary<Type, ContractShape>();
        foreach (var root in roots)
        {
            try
            {
                shapes[root] = ContractWalker.Walk(inspect, root, errors, declared);
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
            {
                errors.Add($"{TypeNames.Short(root)}: System.Text.Json cannot build a contract for it: {ex.Message}");
            }
        }

        if (roots.Count > 0)
        {
            var used = shapes.Values.SelectMany(s => s.Features).ToHashSet(StringComparer.Ordinal);
            foreach (var feature in featureRanks.Keys.Where(f => !used.Contains(f)))
                errors.Add($"Feature \"{feature}\" is declared but no [Gate] uses it. Remove it, or gate a property with it.");
        }

        if (errors.Count > 0)
            throw new TierFenceConfigurationException(errors.Distinct(StringComparer.Ordinal).ToArray());

        return new TierPolicy(tiers, featureRanks, delays, shapes, _jsonOptions, inspect, _timeProvider);
    }

    private Tier[] BuildTiers(List<string> errors)
    {
        var names = _tiers ?? [];
        if (names.Length == 0)
            errors.Add("No tiers are declared. Call Tiers(\"lowest\", ..., \"highest\").");

        var tiers = new List<Tier>();
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name))
                errors.Add("A tier has an empty name.");
            else if (tiers.Any(t => t.Name == name))
                errors.Add($"Tier \"{name}\" is declared twice.");
            else
                tiers.Add(new Tier(name, tiers.Count));
        }

        return [.. tiers];
    }

    private Dictionary<string, int> BuildFeatures(Tier[] tiers, List<string> errors)
    {
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, from) in _features)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add("A feature has an empty name.");
                continue;
            }

            if (name == ReservedFeature)
            {
                errors.Add($"\"{ReservedFeature}\" cannot be a feature name. Use [Public] for properties every tier sees.");
                continue;
            }

            var tier = tiers.FirstOrDefault(t => t.Name == from);
            if (tier.Name is null)
                errors.Add($"Feature \"{name}\" unlocks from \"{from}\", which is not a declared tier. Tiers: {Names(tiers)}.");

            // An unknown tier still registers the feature, so gates using it don't add noise.
            if (!ranks.TryAdd(name, tier.Name is null ? int.MaxValue : tier.Rank))
                errors.Add($"Feature \"{name}\" is declared twice.");
        }

        return ranks;
    }

    private TimeSpan?[] BuildDelays(Tier[] tiers, List<string> errors)
    {
        var delays = new TimeSpan?[tiers.Length];
        foreach (var (delay, names) in _delays)
        {
            if (delay <= TimeSpan.Zero)
                errors.Add($"Delay {delay} must be positive.");
            if (names.Length == 0)
                errors.Add($"Delay {delay} names no tiers.");

            foreach (var name in names)
            {
                var tier = tiers.FirstOrDefault(t => t.Name == name);
                if (tier.Name is null)
                    errors.Add($"Delay names \"{name}\", which is not a declared tier. Tiers: {Names(tiers)}.");
                else if (delays[tier.Rank] is not null)
                    errors.Add($"Tier \"{name}\" has more than one delay.");
                else
                    delays[tier.Rank] = delay;
            }
        }

        return delays;
    }

    private List<Type> FindTypes(List<string> errors)
    {
        var roots = new List<Type>();
        foreach (var type in _types)
        {
            if (Annotations.IsFenced(type))
                roots.Add(type);
            else
                errors.Add($"{TypeNames.Short(type)}: is added with AddType<T>() but is not [TierFenced].");
        }

        foreach (var type in _assemblies.Distinct().SelectMany(LoadableTypes))
        {
            if (Annotations.IsFenced(type))
            {
                if (!type.IsGenericTypeDefinition)
                    roots.Add(type);
            }
            else
            {
                ReportStrayAttributes(type, errors);
            }
        }

        if (roots.Count == 0)
            errors.Add("No [TierFenced] types are registered. Call AddTypesFrom(assembly) or AddType<T>().");

        return [.. roots.Distinct().OrderBy(TypeNames.Qualified, StringComparer.Ordinal)];
    }

    private static void ReportStrayAttributes(Type type, List<string> errors)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var property in type.GetProperties(all))
        {
            if (!Annotations.Read(property).IsEmpty)
                errors.Add(ContractWalker.StrayAttributes($"{TypeNames.Short(type)}.{property.Name}", type));
        }
    }

    private static Type[] LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return [.. ex.Types.OfType<Type>()];
        }
    }

    private static string Names(Tier[] tiers) =>
        tiers.Length == 0 ? "none" : string.Join(", ", tiers.Select(t => t.Name));
}
