using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TierFence.Internal;

namespace TierFence;

/// <summary>
/// The validated tier setup. Build it once at startup with <see cref="Create"/> and share it;
/// it is immutable and thread-safe.
/// </summary>
public sealed class TierPolicy
{
    private readonly Tier[] _tiers;
    private readonly TimeSpan?[] _delays;
    private readonly JsonSerializerOptions[] _serializerOptions;
    private readonly JsonSerializerOptions _inspectOptions;
    private readonly Dictionary<Type, FencedType> _types;
    private readonly CatalogFeature[] _features;
    private readonly ConcurrentDictionary<Type, CatalogFeature[]> _featuresReachable = new();
    private readonly ConcurrentDictionary<Type, Func<object, object?>?> _anchorReaders = new();
    private readonly TimeProvider _timeProvider;
    private readonly string _catalog;

    internal TierPolicy(
        Tier[] tiers,
        Dictionary<string, int> featureRanks,
        TimeSpan?[] delays,
        Dictionary<Type, ContractShape> shapes,
        JsonSerializerOptions baseOptions,
        JsonSerializerOptions inspectOptions,
        TimeProvider timeProvider)
    {
        _tiers = tiers;
        _delays = delays;
        _timeProvider = timeProvider;
        _inspectOptions = inspectOptions;
        _serializerOptions = [.. tiers.Select(t => CopyOptions(baseOptions, FenceModifier.For(t, featureRanks, ReleaseCheck(t))))];

        _features = [.. featureRanks
            .OrderBy(f => f.Value)
            .ThenBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => new CatalogFeature(f.Key, tiers[f.Value]))];

        _types = shapes.ToDictionary(
            s => s.Key,
            s => new FencedType(
                new CatalogType(
                    TypeNames.Qualified(s.Key),
                    s.Value.DelayAnchorPath,
                    [.. tiers.Select(t => ContractWalker.Walk(_serializerOptions[t.Rank], s.Key).Paths)]),
                [.. _features.Where(f => s.Value.Features.Contains(f.Name))]));

        var catalogTypes = _types.Values
            .Select(t => t.Catalog)
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToArray();

        _catalog = CatalogWriter.Write(tiers, _features, delays, catalogTypes);
        Fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_catalog)));
    }

    /// <summary>All tiers, lowest first.</summary>
    public IReadOnlyList<Tier> Tiers => _tiers;

    /// <summary>
    /// The policy's JSON settings without any tier applied, read-only. They write fenced types in
    /// full, so use them only where whole documents belong, such as a database serializer, and never
    /// for responses.
    /// </summary>
    public JsonSerializerOptions StorageJsonOptions => _inspectOptions;

    /// <summary>
    /// SHA-256 of <see cref="ExportCatalogJson"/>. Log it at startup to see which entitlement
    /// setup a running instance has.
    /// </summary>
    public string Fingerprint { get; }

    /// <summary>Builds and validates a policy.</summary>
    /// <param name="configure">Declares tiers, features, delays and types.</param>
    /// <exception cref="TierFenceConfigurationException">Lists every problem found.</exception>
    public static TierPolicy Create(Action<TierFenceBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new TierFenceBuilder();
        configure(builder);
        return builder.Build();
    }

    /// <summary>Returns the tier with the given name.</summary>
    /// <param name="name">The tier name, case-sensitive.</param>
    /// <exception cref="ArgumentException">No tier has that name.</exception>
    public Tier GetTier(string name) =>
        TryGetTier(name, out var tier)
            ? tier
            : throw new ArgumentException($"There is no tier \"{name}\". Tiers: {string.Join(", ", _tiers)}.", nameof(name));

    /// <summary>Looks up a tier by name.</summary>
    /// <param name="name">The tier name, case-sensitive.</param>
    /// <param name="tier">The tier, when found.</param>
    public bool TryGetTier(string name, out Tier tier)
    {
        foreach (var candidate in _tiers)
        {
            if (candidate.Name == name)
            {
                tier = candidate;
                return true;
            }
        }

        tier = default;
        return false;
    }

    /// <summary>
    /// Serializer options that write fenced types the way <paramref name="tier"/> may see them.
    /// The options are cached and read-only. Use them for responses only: they refuse to
    /// deserialize fenced types, and for a delayed tier they throw <see cref="UnreleasedItemException"/>
    /// rather than write an item that is not released yet.
    /// </summary>
    /// <param name="tier">A tier of this policy.</param>
    public JsonSerializerOptions GetSerializerOptions(Tier tier) => _serializerOptions[RankOf(tier)];

    /// <summary>
    /// The newest anchor time <paramref name="tier"/> may see, or null when the tier has no delay.
    /// Use it to filter queries.
    /// </summary>
    /// <param name="tier">A tier of this policy.</param>
    public DateTimeOffset? GetCutoff(Tier tier) =>
        _delays[RankOf(tier)] is { } delay ? _timeProvider.GetUtcNow() - delay : null;

    /// <summary>
    /// Whether an item with this anchor is released to <paramref name="tier"/>. For a delayed tier,
    /// a missing anchor means not released.
    /// </summary>
    /// <param name="anchor">The item's <see cref="DelayAnchorAttribute"/> value.</param>
    /// <param name="tier">A tier of this policy.</param>
    public bool IsReleased(DateTimeOffset? anchor, Tier tier) =>
        GetCutoff(tier) is not { } cutoff || (anchor is { } value && value <= cutoff);

    /// <summary>
    /// Whether <paramref name="item"/> is released to <paramref name="tier"/>, judged by its
    /// <see cref="DelayAnchorAttribute"/> property. Items without an anchor are always released.
    /// </summary>
    /// <param name="item">A fenced item, or any other object.</param>
    /// <param name="tier">A tier of this policy.</param>
    public bool IsItemReleased(object item, Tier tier)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_delays[RankOf(tier)] is null)
            return true;

        var readAnchor = _anchorReaders.GetOrAdd(item.GetType(), FindAnchorReader);
        return readAnchor is null || IsReleased((DateTimeOffset?)readAnchor(item), tier);
    }

    /// <summary>Every JSON path <paramref name="tier"/> can see on <paramref name="type"/>, sorted.</summary>
    /// <param name="type">A registered fenced type.</param>
    /// <param name="tier">A tier of this policy.</param>
    public IReadOnlyList<string> GetVisiblePaths(Type type, Tier tier) =>
        [.. Find(type).Catalog.VisibleByRank[RankOf(tier)].Select(p => p.Path).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Features used by the fenced types inside <paramref name="type"/> that <paramref name="tier"/>
    /// does not have, lowest unlocking tier first. <paramref name="type"/> can be a fenced type, a
    /// collection of them or any wrapper around them. Useful for showing what an upgrade would add.
    /// </summary>
    /// <param name="type">The type being returned.</param>
    /// <param name="tier">A tier of this policy.</param>
    public IReadOnlyList<string> GetWithheldFeatures(Type type, Tier tier)
    {
        ArgumentNullException.ThrowIfNull(type);
        var rank = RankOf(tier);
        var features = _featuresReachable.GetOrAdd(type, FeaturesReachableFrom);
        return [.. features.Where(f => f.From.Rank > rank).Select(f => f.Name)];
    }

    /// <summary>
    /// The full entitlement map as indented JSON: features, and per tier the visible JSON paths of
    /// every fenced type. The output is deterministic. Commit it as a test snapshot so entitlement
    /// changes show up in code review.
    /// </summary>
    public string ExportCatalogJson() => _catalog;

    internal static JsonSerializerOptions CopyOptions(JsonSerializerOptions source, Action<JsonTypeInfo>? modifier)
    {
        var resolver = source.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver();
        var copy = new JsonSerializerOptions(source)
        {
            TypeInfoResolver = modifier is null ? resolver : resolver.WithAddedModifier(modifier),
        };
        copy.MakeReadOnly();
        return copy;
    }

    private Func<DateTimeOffset?, bool>? ReleaseCheck(Tier tier) =>
        _delays[tier.Rank] is null ? null : anchor => IsReleased(anchor, tier);

    private Func<object, object?>? FindAnchorReader(Type type)
    {
        if (!Annotations.IsFenced(type))
            return null;

        return _inspectOptions.GetTypeInfo(type).Properties
            .FirstOrDefault(p => Annotations.Read(p.AttributeProvider).IsDelayAnchor)?.Get;
    }

    private CatalogFeature[] FeaturesReachableFrom(Type type)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fenced in ContractWalker.FindFencedTypes(_inspectOptions, type))
        {
            if (_types.TryGetValue(fenced, out var known))
                used.UnionWith(known.Features.Select(f => f.Name));
            else
                used.UnionWith(ContractWalker.Walk(_inspectOptions, fenced).Features);
        }

        return [.. _features.Where(f => used.Contains(f.Name))];
    }

    private int RankOf(Tier tier)
    {
        if (tier.Rank >= 0 && tier.Rank < _tiers.Length && _tiers[tier.Rank] == tier)
            return tier.Rank;

        throw new ArgumentException($"Tier \"{tier.Name}\" with rank {tier.Rank} does not belong to this policy. Get tiers from GetTier or Tiers.", nameof(tier));
    }

    private FencedType Find(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return _types.TryGetValue(type, out var fenced)
            ? fenced
            : throw new ArgumentException($"{TypeNames.Short(type)} is not a registered [TierFenced] type.", nameof(type));
    }

    private sealed record FencedType(CatalogType Catalog, IReadOnlyList<CatalogFeature> Features);
}
