using Microsoft.CodeAnalysis;

namespace TierFence.Analyzers;

/// <summary>The attribute types the analyzer looks for, resolved once per compilation.</summary>
internal sealed class KnownSymbols
{
    // System.Text.Json.Serialization.JsonIgnoreCondition.Always
    private const int IgnoreAlways = 1;

    private readonly INamedTypeSymbol _tierFenced;
    private readonly INamedTypeSymbol _gate;
    private readonly INamedTypeSymbol _public;
    private readonly INamedTypeSymbol? _jsonIgnore;
    private readonly INamedTypeSymbol? _jsonInclude;

    private KnownSymbols(Compilation compilation, INamedTypeSymbol tierFenced, INamedTypeSymbol gate, INamedTypeSymbol @public)
    {
        _tierFenced = tierFenced;
        _gate = gate;
        _public = @public;
        _jsonIgnore = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIgnoreAttribute");
        _jsonInclude = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIncludeAttribute");
    }

    /// <summary>Returns null when the compilation doesn't reference TierFence.</summary>
    public static KnownSymbols? Find(Compilation compilation) =>
        compilation.GetTypeByMetadataName("TierFence.TierFencedAttribute") is { } tierFenced
        && compilation.GetTypeByMetadataName("TierFence.GateAttribute") is { } gate
        && compilation.GetTypeByMetadataName("TierFence.PublicAttribute") is { } @public
            ? new KnownSymbols(compilation, tierFenced, gate, @public)
            : null;

    /// <summary>[TierFenced] is inherited, so a type is fenced when it or any base type has it.</summary>
    public bool IsFenced(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (Has(current, _tierFenced))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the serializer writes the property: it has a public getter or [JsonInclude], and no
    /// [JsonIgnore] that always ignores it. Others never reach a response, so they need no attribute.
    /// </summary>
    public bool IsWritten(IPropertySymbol property)
    {
        if (property.GetMethod is not { } getter || IsAlwaysIgnored(property))
            return false;

        return (property.DeclaredAccessibility == Accessibility.Public && getter.DeclaredAccessibility == Accessibility.Public)
            || Has(property, _jsonInclude);
    }

    /// <summary>
    /// The property's [Gate] and [Public], including those on the properties it overrides, as the
    /// startup check reads them. The nearest [Gate] wins.
    /// </summary>
    public (AttributeData? Gate, IPropertySymbol? GateOwner, bool IsPublic) ReadAnnotation(IPropertySymbol property)
    {
        AttributeData? gate = null;
        IPropertySymbol? gateOwner = null;
        var isPublic = false;

        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            foreach (var attribute in current.GetAttributes())
            {
                if (gate is null && Is(attribute, _gate))
                {
                    gate = attribute;
                    gateOwner = current;
                }
                else if (Is(attribute, _public))
                {
                    isPublic = true;
                }
            }
        }

        return (gate, gateOwner, isPublic);
    }

    /// <summary>[Gate("")], [Gate(" ")] or [Gate(null)]. A gate whose argument doesn't compile is left to the compiler.</summary>
    public static bool HasBlankFeature(AttributeData gate) =>
        gate.AttributeConstructor is not null
        && gate.ConstructorArguments.Length == 1
        && gate.ConstructorArguments[0].Kind != TypedConstantKind.Error
        && string.IsNullOrWhiteSpace(gate.ConstructorArguments[0].Value as string);

    private bool IsAlwaysIgnored(IPropertySymbol property)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (!Is(attribute, _jsonIgnore))
                continue;

            foreach (var argument in attribute.NamedArguments)
            {
                if (argument.Key == "Condition")
                    return argument.Value.Value is int condition && condition == IgnoreAlways;
            }

            return true;
        }

        return false;
    }

    private static bool Has(ISymbol symbol, INamedTypeSymbol? attributeType)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (Is(attribute, attributeType))
                return true;
        }

        return false;
    }

    private static bool Is(AttributeData attribute, INamedTypeSymbol? attributeType) =>
        attributeType is not null && SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeType);
}
